package com.droidlink.companion;

import android.os.Handler;
import android.os.Looper;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.io.RandomAccessFile;
import java.net.ConnectException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.HttpURLConnection;
import java.net.InetAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.net.SocketTimeoutException;
import java.net.URL;
import java.net.URLEncoder;
import java.net.UnknownHostException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * 与电脑端 {@code LanChannel} 通信的客户端，实现 docs/lan-protocol.md 的 v1 协议。
 * 不依赖任何第三方库：UDP 发现用 DatagramSocket，HTTP 用 HttpURLConnection，JSON 用 org.json。
 */
public final class LanClient {

    interface Route {
        void bind(DatagramSocket socket) throws IOException;
        HttpURLConnection open(URL url) throws IOException;
    }

    private volatile Route route;

    void setRoute(Route current) {
        route = current;
    }

    public interface Callback<T> {
        void onSuccess(T value);

        void onError(String message);
    }

    public static final class PairResult {
        public final String name;
        public final String token;

        PairResult(String name, String token) {
            this.name = name;
            this.token = token;
        }
    }

    public interface ProgressCallback {
        void onProgress(int percent);
    }

    private static final int DISCOVERY_PORT = 47801;
    private static final int DISCOVERY_TIMEOUT_MS = 3000;
    private static final int CHUNK_SIZE = 1024 * 1024;
    private static final String DISCOVER_REQUEST = "{\"type\":\"droidlink.discover\",\"version\":1}";

    private final ExecutorService io = Executors.newCachedThreadPool();
    private final Handler main = new Handler(Looper.getMainLooper());

    /** 先验证上次地址，再用 UDP 定位换过地址或端口的电脑。未验证前绝不发送令牌。 */
    public void discover(Peer saved, String token, boolean reconnect, Callback<List<Peer>> callback) {
        io.execute(() -> {
            Map<String, Peer> found = new LinkedHashMap<>();

            if (reconnect && saved != null && verify(saved, token)) {
                DiagnosticLog.event("已验证上次连接地址");
                main.post(() -> callback.onSuccess(Collections.singletonList(saved)));
                return;
            }

            try (DatagramSocket socket = new DatagramSocket()) {
                Route selected = route;
                if (selected != null) selected.bind(socket);
                socket.setBroadcast(true);
                socket.setSoTimeout(400);

                List<InetAddress> targets = broadcastTargets();
                if (saved != null) targets.add(InetAddress.getByName(saved.host));
                byte[] payload = DISCOVER_REQUEST.getBytes(StandardCharsets.UTF_8);
                long deadline = System.currentTimeMillis() + DISCOVERY_TIMEOUT_MS;
                long nextSend = 0;

                while (!io.isShutdown() && System.currentTimeMillis() < deadline) {
                    if (System.currentTimeMillis() >= nextSend) {
                        for (InetAddress target : targets) {
                            try {
                                socket.send(new DatagramPacket(payload, payload.length, target, DISCOVERY_PORT));
                            } catch (IOException ignored) {
                                // 某个网卡不支持广播时跳过
                            }
                        }
                        nextSend = System.currentTimeMillis() + 900;
                    }

                    try {
                        byte[] buffer = new byte[2048];
                        DatagramPacket packet = new DatagramPacket(buffer, buffer.length);
                        socket.receive(packet);
                        Peer peer = parseAnnounce(packet);
                        if (peer == null || found.containsKey(peer.key()) || found.size() >= 24) continue;
                        boolean trusted = saved != null && (peer.key().equals(saved.key()) ||
                                peer.name.equals(saved.name)) && verify(peer, token);
                        Peer candidate = new Peer(peer.name, peer.host, peer.port, trusted);
                        if (trusted && reconnect) {
                            DiagnosticLog.event("UDP 重新发现并验证成功");
                            main.post(() -> callback.onSuccess(Collections.singletonList(candidate)));
                            return;
                        }
                        found.put(peer.key(), candidate);
                    } catch (SocketTimeoutException timeout) {
                        // 继续等到 deadline
                    }
                }
            } catch (Exception ex) {
                DiagnosticLog.error("网络请求异常", ex);
                main.post(() -> callback.onError(describe(ex)));
                return;
            }

            List<Peer> peers = new ArrayList<>(found.values());
            main.post(() -> callback.onSuccess(peers));
        });
    }

    private boolean verify(Peer peer, String token) {
        if (token == null) return false;
        HttpURLConnection connection = null;
        try {
            String nonce = java.util.UUID.randomUUID().toString().replace("-", "");
            connection = open(new URL("http://" + peer.key() + "/api/ping?nonce=" + nonce), null);
            connection.setConnectTimeout(1200);
            connection.setReadTimeout(1200);
            if (connection.getResponseCode() != 200) return false;
            JSONObject reply = new JSONObject(readBody(connection));
            if (!"DroidLink".equals(reply.optString("service")) || reply.optInt("version") != 1)
                return false;
            JSONArray proofs = reply.getJSONArray("proofs");
            byte[] key = java.security.MessageDigest.getInstance("SHA-256")
                    .digest(token.getBytes(StandardCharsets.UTF_8));
            javax.crypto.Mac mac = javax.crypto.Mac.getInstance("HmacSHA256");
            mac.init(new javax.crypto.spec.SecretKeySpec(key, "HmacSHA256"));
            StringBuilder expected = new StringBuilder();
            for (byte b : mac.doFinal(nonce.getBytes(StandardCharsets.US_ASCII))) {
                expected.append(Character.forDigit((b >>> 4) & 15, 16));
                expected.append(Character.forDigit(b & 15, 16));
            }
            for (int i = 0; i < proofs.length(); i++) {
                if (expected.toString().equalsIgnoreCase(proofs.getString(i))) return true;
            }
        } catch (Exception ignored) {
            DiagnosticLog.event("验证未通过 " + ignored.getClass().getSimpleName());
        } finally {
            if (connection != null) connection.disconnect();
        }
        return false;
    }

    /** 用 6 位配对码换取令牌。 */
    public void pair(String host, int port, String code, String deviceName, Callback<PairResult> callback) {
        io.execute(() -> {
            HttpURLConnection connection = null;
            try {
                connection = open(new URL("http://" + host + ":" + port + "/api/pair"), null);
                connection.setRequestMethod("POST");
                connection.setConnectTimeout(5000);
                connection.setReadTimeout(10000);
                connection.setDoOutput(true);
                connection.setRequestProperty("Content-Type", "application/json");

                JSONObject body = new JSONObject();
                body.put("code", code);
                body.put("device", deviceName);

                byte[] bytes = body.toString().getBytes(StandardCharsets.UTF_8);
                connection.setFixedLengthStreamingMode(bytes.length);
                try (OutputStream output = connection.getOutputStream()) {
                    output.write(bytes);
                }

                int status = connection.getResponseCode();
                if (status != 200) {
                    String message = readError(connection, status);
                    main.post(() -> callback.onError(message));
                    return;
                }

                JSONObject response = new JSONObject(readBody(connection));
                String token = response.optString("token", "");
                if (token.isEmpty()) {
                    main.post(() -> callback.onError("电脑没有返回令牌"));
                    return;
                }

                String name = response.optString("name", host);
                main.post(() -> callback.onSuccess(new PairResult(name, token)));
            } catch (Exception ex) {
                DiagnosticLog.error("网络请求异常", ex);
                main.post(() -> callback.onError(describe(ex)));
            } finally {
                if (connection != null) {
                    connection.disconnect();
                }
            }
        });
    }

    /** 读取目录列表。path 为空字符串表示根目录。 */
    public void list(String host, int port, String token, String path, Callback<List<Entry>> callback) {
        io.execute(() -> {
            HttpURLConnection connection = null;
            try {
                connection = open(new URL(
                        "http://" + host + ":" + port + "/api/files?path=" + encode(path)), token);

                int status = connection.getResponseCode();
                if (status != 200) {
                    if (status == 401) DiagnosticLog.event("HTTP 鉴权失败 401");
                    String message = status == 401 ? "配对已失效，请重新输入配对码" : readError(connection, status);
                    main.post(() -> callback.onError(message));
                    return;
                }

                JSONArray array = new JSONArray(readBody(connection));
                List<Entry> entries = new ArrayList<>();
                for (int i = 0; i < array.length(); i++) {
                    JSONObject item = array.getJSONObject(i);
                    entries.add(new Entry(
                            item.optString("name"),
                            item.optBoolean("isDirectory"),
                            item.optLong("size"),
                            item.optString("modifiedAt")));
                }

                main.post(() -> callback.onSuccess(entries));
            } catch (Exception ex) {
                DiagnosticLog.error("网络请求异常", ex);
                main.post(() -> callback.onError(describe(ex)));
            } finally {
                if (connection != null) {
                    connection.disconnect();
                }
            }
        });
    }

    /**
     * 可续传下载：写入 partFile，若已存在则用 Range 从末尾续传。
     * 成功后回调已下载的总字节数，由调用方决定落盘位置。
     */
    public void download(
            String host,
            int port,
            String token,
            String path,
            File partFile,
            ProgressCallback progress,
            Callback<Long> callback) {
        io.execute(() -> {
            HttpURLConnection connection = null;

            try {
                long offset = partFile.length();

                connection = open(new URL(
                        "http://" + host + ":" + port + "/api/files/content?path=" + encode(path)), token);

                if (offset > 0) {
                    connection.setRequestProperty("Range", "bytes=" + offset + "-");
                }

                int status = connection.getResponseCode();

                if (status == 416) {
                    // 已经下载完整（本地字节数等于文件大小），直接收尾
                    long done = partFile.length();
                    main.post(() -> callback.onSuccess(done));
                    return;
                }

                if (status != 200 && status != 206) {
                    if (status == 401) DiagnosticLog.event("HTTP 鉴权失败 401");
                    String message = status == 401 ? "配对已失效，请重新输入配对码" : readError(connection, status);
                    main.post(() -> callback.onError(message));
                    return;
                }

                // 服务器忽略了 Range（返回 200）时必须从头写，否则会拼接出损坏文件
                boolean append = offset > 0 && status == 206;
                long start = append ? offset : 0;

                if (!append && partFile.exists() && !partFile.delete()) {
                    throw new IOException("无法重置临时文件");
                }

                long remaining = connection.getContentLengthLong();
                long total = remaining > 0 ? start + remaining : 0;

                try (InputStream input = connection.getInputStream();
                     FileOutputStream output = new FileOutputStream(partFile, append)) {
                    byte[] buffer = new byte[81920];
                    long written = start;
                    int read;
                    int lastPercent = -1;

                    while ((read = input.read(buffer)) > 0) {
                        output.write(buffer, 0, read);
                        written += read;
                        if (total > 0) {
                            int percent = (int) (written * 100 / total);
                            if (percent != lastPercent) {
                                lastPercent = percent;
                                int value = percent;
                                main.post(() -> progress.onProgress(value));
                            }
                        }
                    }

                    output.flush();
                }

                long size = partFile.length();
                main.post(() -> callback.onSuccess(size));
            } catch (Exception ex) {
                DiagnosticLog.error("网络请求异常", ex);
                main.post(() -> callback.onError(describe(ex)));
            } finally {
                if (connection != null) {
                    connection.disconnect();
                }
            }
        });
    }

    /**
     * 可续传上传：先问服务器已收到多少字节，再从该位置按 1 MB 分片续传，最后收尾。
     * 中途断开后重新上传同一个文件会自动续上。
     */
    public void upload(
            String host,
            int port,
            String token,
            File file,
            String directory,
            String fileName,
            ProgressCallback progress,
            Callback<Long> callback) {
        io.execute(() -> {
            try {
                long total = file.length();
                long received = queryUploadOffset(host, port, token, directory, fileName);

                if (received > total) {
                    main.post(() -> callback.onError("服务器上的临时文件比本地大，请换个文件名重试"));
                    return;
                }

                if (received < total) {
                    try (RandomAccessFile source = new RandomAccessFile(file, "r")) {
                        source.seek(received);

                        while (received < total) {
                            int size = (int) Math.min(CHUNK_SIZE, total - received);
                            byte[] buffer = new byte[size];
                            source.readFully(buffer);

                            long written = sendChunk(host, port, token, directory, fileName, received, buffer);
                            received = written >= 0 ? written : received + size;

                            int percent = (int) (received * 100 / total);
                            main.post(() -> progress.onProgress(percent));
                        }
                    }
                }

                completeUpload(host, port, token, directory, fileName);
                long finalSize = file.length();
                main.post(() -> callback.onSuccess(finalSize));
            } catch (Exception ex) {
                DiagnosticLog.error("网络请求异常", ex);
                main.post(() -> callback.onError(describe(ex)));
            }
        });
    }

    private long queryUploadOffset(String host, int port, String token, String directory, String fileName)
            throws IOException {
        HttpURLConnection connection = null;
        try {
            connection = open(new URL("http://" + host + ":" + port + "/api/files/upload/offset?path="
                    + encode(directory) + "&name=" + encode(fileName)), token);

            int status = connection.getResponseCode();
            if (status != 200) {
                throw new IOException(readError(connection, status));
            }

            return parseReceived(readBody(connection), 0);
        } finally {
            if (connection != null) {
                connection.disconnect();
            }
        }
    }

    /** 发送一段数据；返回服务器累计收到的字节数。 */
    private long sendChunk(
            String host,
            int port,
            String token,
            String directory,
            String fileName,
            long offset,
            byte[] chunk) throws IOException {
        HttpURLConnection connection = null;
        try {
            connection = open(new URL("http://" + host + ":" + port + "/api/files/upload/chunk?path="
                    + encode(directory) + "&name=" + encode(fileName) + "&offset=" + offset), token);
            connection.setRequestMethod("POST");
            connection.setDoOutput(true);
            connection.setRequestProperty("Content-Type", "application/octet-stream");
            connection.setFixedLengthStreamingMode(chunk.length);

            try (OutputStream output = connection.getOutputStream()) {
                output.write(chunk);
            }

            int status = connection.getResponseCode();
            if (status == 409) {
                // 偏移不一致：按服务器返回的位置重新对齐
                String body = readBody(connection);
                return parseReceived(body, -1);
            }

            if (status != 200) {
                throw new IOException(readError(connection, status));
            }

            return parseReceived(readBody(connection), -1);
        } finally {
            if (connection != null) {
                connection.disconnect();
            }
        }
    }

    private void completeUpload(String host, int port, String token, String directory, String fileName)
            throws IOException {
        HttpURLConnection connection = null;
        try {
            connection = open(new URL("http://" + host + ":" + port + "/api/files/upload/complete?path="
                    + encode(directory) + "&name=" + encode(fileName)), token);
            connection.setRequestMethod("POST");
            connection.setDoOutput(true);
            connection.setFixedLengthStreamingMode(0);
            connection.getOutputStream().close();

            int status = connection.getResponseCode();
            if (status != 200) {
                throw new IOException(readError(connection, status));
            }
        } finally {
            if (connection != null) {
                connection.disconnect();
            }
        }
    }

    public void shutdown() {
        io.shutdownNow();
    }

    private static Peer parseAnnounce(DatagramPacket packet) {
        try {
            String json = new String(packet.getData(), 0, packet.getLength(), StandardCharsets.UTF_8);
            JSONObject obj = new JSONObject(json);

            if (!"droidlink.announce".equals(obj.optString("type"))) {
                return null;
            }

            int port = obj.optInt("port", 0);
            if (port <= 0 || port > 65535 || obj.optInt("version") != 1) {
                return null;
            }

            return new Peer(
                    obj.optString("name", "DroidLink"),
                    packet.getAddress().getHostAddress(),
                    port,
                    false);
        } catch (Exception ex) {
            return null;
        }
    }

    private static List<InetAddress> broadcastTargets() throws IOException {
        Set<InetAddress> targets = new LinkedHashSet<>();
        targets.add(InetAddress.getByName("255.255.255.255"));

        for (NetworkInterface nic : Collections.list(NetworkInterface.getNetworkInterfaces())) {
            if (!nic.isUp() || nic.isLoopback()) {
                continue;
            }

            for (InterfaceAddress address : nic.getInterfaceAddresses()) {
                InetAddress broadcast = address.getBroadcast();
                if (broadcast != null) {
                    targets.add(broadcast);
                }
            }
        }

        return new ArrayList<>(targets);
    }

    private static long parseReceived(String json, long fallback) {
        try {
            return new JSONObject(json).optLong("received", fallback);
        } catch (org.json.JSONException ex) {
            return fallback;
        }
    }

    private HttpURLConnection open(URL url, String token) throws IOException {
        Route selected = route;
        HttpURLConnection connection = selected == null
                ? (HttpURLConnection) url.openConnection() : selected.open(url);
        connection.setInstanceFollowRedirects(false);
        connection.setConnectTimeout(5000);
        connection.setReadTimeout(30000);
        if (token != null && !token.isEmpty()) {
            connection.setRequestProperty("Authorization", "Bearer " + token);
        }
        return connection;
    }

    private static String encode(String value) throws IOException {
        return URLEncoder.encode(value == null ? "" : value, "UTF-8");
    }

    private static String readBody(HttpURLConnection connection) throws IOException {
        try (InputStream input = connection.getInputStream();
             ByteArrayOutputStream output = new ByteArrayOutputStream()) {
            byte[] buffer = new byte[8192];
            int read;
            while ((read = input.read(buffer)) > 0) {
                if (output.size() + read > 16 * 1024 * 1024) throw new IOException("电脑响应过大");
                output.write(buffer, 0, read);
            }
            return output.toString("UTF-8");
        }
    }

    private static String readError(HttpURLConnection connection, int status) {
        DiagnosticLog.event("HTTP 错误 " + status);
        try (InputStream error = connection.getErrorStream()) {
            if (error != null) {
                ByteArrayOutputStream output = new ByteArrayOutputStream();
                byte[] buffer = new byte[8192];
                int read;
                while ((read = error.read(buffer)) > 0) {
                    output.write(buffer, 0, read);
                }

                String message = new JSONObject(output.toString("UTF-8")).optString("error", "");
                if (!message.isEmpty()) {
                    return message;
                }
            }
        } catch (Exception ignored) {
            // 回退到状态码
        }

        return "HTTP " + status;
    }

    private static String describe(Exception ex) {
        if (ex instanceof SocketTimeoutException) {
            return "连接超时：请确认手机与电脑在同一 Wi-Fi";
        }
        if (ex instanceof UnknownHostException) {
            return "找不到电脑地址";
        }
        if (ex instanceof ConnectException) {
            return "无法连接电脑：请检查 Windows 防火墙是否放行";
        }

        String message = ex.getMessage();
        return message == null || message.isEmpty() ? ex.getClass().getSimpleName() : message;
    }
}
