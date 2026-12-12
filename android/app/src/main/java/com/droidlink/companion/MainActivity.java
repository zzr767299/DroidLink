package com.droidlink.companion;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;
import android.text.InputType;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.ProgressBar;
import android.widget.TextView;
import android.widget.Toast;

import android.Manifest;
import android.content.pm.PackageManager;
import android.provider.Settings;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.util.ArrayList;
import java.util.List;

/**
 * DroidLink 手机端：自动发现电脑 → 配对 → 浏览/下载/上传文件。
 * 所有网络操作都在 LanClient 的后台线程执行，这里只做界面与状态。
 */
public final class MainActivity extends Activity {

    private static final int REQUEST_PICK_FILE = 1001;
    private static final int REQUEST_SCAN = 1002;
    private static final int REQUEST_EXPORT = 1003;
    private static final int REQUEST_CAMERA = 1004;

    private WifiAssist wifi;
    private TextView wifiState;
    private boolean autoConnect;
    private boolean promptWifi;
    private boolean resumed;
    private boolean waitingForWifi;

    private enum Mode { DISCOVER, FILES }

    private final LanClient client = new LanClient();
    private final List<Peer> peers = new ArrayList<>();
    private final List<Entry> entries = new ArrayList<>();
    private final ListAdapter adapter = new ListAdapter();

    private Prefs prefs;
    private TextView statusText;
    private TextView pathText;
    private ProgressBar progress;
    private ListView listView;
    private Button scanButton;
    private Button discoverButton;
    private int generation;
    private Intent pendingShare;
    private boolean busy;
    private boolean externalActivity;
    private Button connectButton;
    private Button refreshButton;
    private Button upButton;
    private Button uploadButton;

    private Mode mode = Mode.DISCOVER;
    private String currentPath = "";
    private String host;
    private int port;
    private String token;
    private String pcName;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        setContentView(R.layout.activity_main);

        prefs = new Prefs(this);
        wifi = new WifiAssist(this, this::onWifiChanged);
        bindViews();
        externalActivity = savedInstanceState != null && savedInstanceState.getBoolean("external");
        if (!handlePairLink(getIntent())) {
            if (Intent.ACTION_SEND.equals(getIntent().getAction())) pendingShare = getIntent();
            autoConnect = !externalActivity;
            promptWifi = savedInstanceState == null;
        }
    }

    @Override protected void onSaveInstanceState(Bundle state) {
        state.putBoolean("external", externalActivity);
        super.onSaveInstanceState(state);
    }

    @Override protected void onStart() {
        super.onStart();
        wifi.start();
        updateWifi();
    }

    @Override protected void onRestart() {
        super.onRestart();
        if (!externalActivity && !busy) {
            autoConnect = true;
            promptWifi = true;
        }
    }

    @Override protected void onResume() {
        super.onResume();
        resumed = true;
        if (autoConnect && !externalActivity) {
            autoConnect = false;
            if (promptWifi && wifi.disabled()) {
                promptWifi = false;
                openWifi(true);
            } else {
                connectWhenReady();
            }
        }
    }

    @Override protected void onPause() {
        resumed = false;
        super.onPause();
    }

    @Override protected void onStop() {
        wifi.stop();
        super.onStop();
    }

    private void updateWifi() {
        if (!busy && mode == Mode.DISCOVER) client.setRoute(wifi.route());
        wifiState.setText(wifi.connected() ? "Wi-Fi 已连接" : wifi.disabled() ? "Wi-Fi 已关闭" : "等待 Wi-Fi");
    }

    private void openWifi(boolean automatic) {
        externalActivity = wifi.requestWifi(automatic);
        if (!externalActivity) connectWhenReady();
    }

    private void onWifiChanged() {
        updateWifi();
        if (externalActivity || !resumed) return;
        if (!wifi.connected()) {
            waitingForWifi = true;
            if (!busy || mode == Mode.DISCOVER) resetDiscovery();
            statusText.setText("Wi-Fi 已断开，网络恢复后将重新连接");
        } else if (!busy || (mode == Mode.DISCOVER && waitingForWifi)) {
            connectWhenReady();
        }
    }

    private void connectWhenReady() {
        updateWifi();
        waitingForWifi = !wifi.connected();
        if (waitingForWifi && wifi.disabled()) {
            resetDiscovery();
            statusText.setText("请点 Wi-Fi 打开系统开关，连网后会自动搜索电脑");
            return;
        }
        discover(true);
    }

    private void requestScan() {
        generation++;
        setBusy(false);
        DiagnosticLog.event("点击扫码配对");
        try {
            if (checkSelfPermission(Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
                DiagnosticLog.event("请求相机权限");
                requestPermissions(new String[]{Manifest.permission.CAMERA}, REQUEST_CAMERA);
                return;
            }
            launchScan();
        } catch (RuntimeException ex) {
            DiagnosticLog.error("相机授权异常", ex);
            scannerError();
        }
    }

    @Override public void onRequestPermissionsResult(int request, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(request, permissions, results);
        if (request != REQUEST_CAMERA) return;
        if (results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED) {
            DiagnosticLog.event("相机权限已授予");
            launchScan();
        } else {
            DiagnosticLog.event("相机权限被拒绝");
            new AlertDialog.Builder(this).setTitle("扫码需要相机权限")
                    .setMessage("可在应用设置中允许相机，或点「发现电脑」输入六位配对码。")
                    .setPositiveButton("应用设置", (d, w) -> {
                        try {
                            startActivity(new Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS,
                                    Uri.parse("package:" + getPackageName())));
                        } catch (RuntimeException e) { DiagnosticLog.error("打开设置失败", e); }
                    }).setNegativeButton("取消", null).show();
        }
    }

    private void launchScan() {
        try {
            externalActivity = true;
            DiagnosticLog.event("启动扫码相机");
            startActivityForResult(new Intent(this, ScanActivity.class), REQUEST_SCAN);
        } catch (RuntimeException | LinkageError ex) {
            externalActivity = false;
            DiagnosticLog.error("启动扫码页失败", ex);
            scannerError();
        }
    }

    private void scannerError() {
        statusText.setText("相机不可用。请检查权限或关闭其他相机应用，也可点「发现电脑」用六位码配对。");
    }

    private void logMenu() {
        new AlertDialog.Builder(this).setTitle("导出诊断日志")
                .setMessage("包含机型、系统版本、网络状态、扫码步骤和异常堆栈。不会记录密码、配对码或文件内容。")
                .setPositiveButton("保存 TXT", (dialog, which) -> {
                    String time = new java.text.SimpleDateFormat("yyyyMMdd-HHmmss", java.util.Locale.ROOT)
                            .format(new java.util.Date());
                    try {
                        externalActivity = true;
                        startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT)
                                .addCategory(Intent.CATEGORY_OPENABLE).setType("text/plain")
                                .putExtra(Intent.EXTRA_TITLE, "DroidLink-" + time + ".txt"), REQUEST_EXPORT);
                    } catch (RuntimeException ex) {
                        externalActivity = false;
                        DiagnosticLog.error("无法启动文件选择器", ex);
                        toast("无法打开系统文件选择器");
                    }
                })
                .setNeutralButton("清除日志", (d, w) -> new AlertDialog.Builder(this)
                        .setMessage("确认清除手机内的诊断日志？")
                        .setPositiveButton("清除", (a, b) -> toast(DiagnosticLog.clear() ? "已清除日志" : "清除失败"))
                        .setNegativeButton("取消", null).show())
                .setNegativeButton("取消", null).show();
    }

    private void exportLog(Uri destination) {
        String header = DroidLinkApp.deviceInfo() + "\n" + wifiState.getText()
                + " | 相机权限 " + (checkSelfPermission(Manifest.permission.CAMERA)
                == PackageManager.PERMISSION_GRANTED ? "已授权" : "未授权");
        new Thread(() -> {
            try (java.io.OutputStream out = getContentResolver().openOutputStream(destination, "wt")) {
                DiagnosticLog.export(out, header);
            } catch (Exception ex) {
                DiagnosticLog.error("导出失败", ex);
                runOnUiThread(() -> toast("日志保存失败，请重新选择保存位置"));
                return;
            }
            runOnUiThread(() -> toast("TXT 日志已保存"));
        }, "export-log").start();
    }

    /** 处理二维码：droidlink://pair?v=1&h=ip&p=port&c=code&n=name */
    private boolean handlePairLink(Intent intent) {
        if (intent == null || !Intent.ACTION_VIEW.equals(intent.getAction())) {
            return false;
        }

        Uri uri = intent.getData();
        if (uri == null ||
                !"droidlink".equalsIgnoreCase(uri.getScheme()) ||
                !"pair".equalsIgnoreCase(uri.getHost())) {
            return false;
        }

        setIntent(new Intent());
        String address = uri.getQueryParameter("h");
        String portText = uri.getQueryParameter("p");
        String code = uri.getQueryParameter("c");
        String name = uri.getQueryParameter("n");

        if (!"1".equals(uri.getQueryParameter("v")) || !validAddress(address) ||
                portText == null || code == null || !code.matches("[0-9]{6}")) {
            statusText.setText("二维码内容不完整，请刷新电脑端二维码后重试");
            return true;
        }

        int parsedPort;
        try {
            parsedPort = Integer.parseInt(portText);
            if (parsedPort < 1 || parsedPort > 65535) throw new NumberFormatException();
        } catch (NumberFormatException ex) {
            statusText.setText("二维码中的端口无效");
            return true;
        }

        DiagnosticLog.event("配对链接校验通过");
        Peer target = new Peer(name, address, parsedPort, false);
        new AlertDialog.Builder(this)
                .setTitle("配对此电脑？")
                .setMessage(target.key() + " · 请确认这是你电脑上的二维码")
                .setPositiveButton("配对", (dialog, which) -> pair(target, code))
                .setNegativeButton("取消", null)
                .show();
        return true;
    }

    private static boolean validAddress(String host) {
        return host != null && android.util.Patterns.IP_ADDRESS.matcher(host).matches()
                && host.indexOf(':') < 0;
    }

    /** 处理“分享到 DroidLink”：把文件直接上传到电脑当前目录。 */
    private boolean handleIncomingShare(Intent intent) {
        if (intent == null || !Intent.ACTION_SEND.equals(intent.getAction())) {
            return false;
        }

        Uri uri = intent.getParcelableExtra(Intent.EXTRA_STREAM);
        if (uri == null) {
            return false;
        }

        if (token == null || host == null) {
            statusText.setText("请先配对电脑，再分享文件");
            return false;
        }

        String name = queryName(uri);
        File cache = new File(getCacheDir(), name);

        try (InputStream input = getContentResolver().openInputStream(uri);
             FileOutputStream output = new FileOutputStream(cache)) {
            if (input == null) {
                throw new IllegalStateException("无法读取分享的文件");
            }

            byte[] buffer = new byte[81920];
            int read;
            while ((read = input.read(buffer)) > 0) {
                output.write(buffer, 0, read);
            }
        } catch (Exception ex) {
            statusText.setText("读取分享文件失败：" + ex.getMessage());
            return false;
        }

        upload(cache, name);
        return true;
    }

    @Override
    protected void onDestroy() {
        generation++;
        client.shutdown();
        super.onDestroy();
    }

    @Override
    public void onBackPressed() {
        if (busy && mode == Mode.FILES) return;
        if (mode == Mode.FILES && !currentPath.isEmpty()) {
            goUp();
            return;
        }

        if (mode == Mode.FILES) {
            discover();
            return;
        }

        super.onBackPressed();
    }

    private void bindViews() {
        statusText = findViewById(R.id.statusText);
        pathText = findViewById(R.id.pathText);
        progress = findViewById(R.id.progress);
        listView = findViewById(R.id.list);
        scanButton = findViewById(R.id.scanButton);
        scanButton.setOnClickListener(v -> requestScan());
        wifiState = findViewById(R.id.wifiState);
        findViewById(R.id.wifiButton).setOnClickListener(v -> wifi.menu(() -> openWifi(false)));
        findViewById(R.id.logButton).setOnClickListener(v -> logMenu());
        discoverButton = findViewById(R.id.discoverButton);
        connectButton = findViewById(R.id.connectButton);
        refreshButton = findViewById(R.id.refreshButton);
        upButton = findViewById(R.id.upButton);
        uploadButton = findViewById(R.id.uploadButton);

        listView.setAdapter(adapter);
        listView.setOnItemClickListener((parent, view, position, id) -> onListItemClicked(position));

        discoverButton.setOnClickListener(v -> discover());
        connectButton.setOnClickListener(v -> promptConnect());
        refreshButton.setOnClickListener(v -> { if (wifi.disabled()) openWifi(false); else connectWhenReady(); });
        upButton.setOnClickListener(v -> goUp());
        uploadButton.setOnClickListener(v -> pickFile());

        upButton.setEnabled(false);
        uploadButton.setEnabled(false);
    }

    private void discover() {
        discover(false);
    }

    private void resetDiscovery() {
        generation++;
        token = null;
        mode = Mode.DISCOVER;
        peers.clear();
        adapter.notifyDataSetChanged();
        pathText.setText("");
        setBusy(false);
    }

    private void discover(boolean reconnect) {
        resetDiscovery();
        client.setRoute(wifi.route());
        int attempt = generation;
        String previousToken = prefs.token();
        Peer saved = previousToken != null && validAddress(prefs.host())
                ? new Peer(prefs.pcName(), prefs.host(), prefs.port(), true) : null;
        DiagnosticLog.event("发现电脑 Wi-Fi=" + wifi.connected() + " 已保存=" + (saved != null)
                + " 自动重连=" + reconnect);
        statusText.setText(saved != null && reconnect
                ? "正在重连上次配对的电脑…" : "正在搜索电脑，也可直接扫码配对");
        setBusy(true);
        scanButton.setEnabled(true);
        connectButton.setEnabled(true);

        client.discover(saved, previousToken, reconnect, new LanClient.Callback<List<Peer>>() {
            @Override
            public void onSuccess(List<Peer> value) {
                if (attempt != generation) return;
                DiagnosticLog.event("发现结果 数量=" + value.size());
                if (reconnect && !value.isEmpty() && value.get(0).paired) {
                    connected(value.get(0), previousToken);
                    return;
                }
                setBusy(false);
                peers.clear();
                peers.addAll(value);
                adapter.notifyDataSetChanged();
                statusText.setText(value.isEmpty()
                        ? "未找到电脑。请检查同一局域网和电脑防火墙，或扫码配对。"
                        : "找到 " + value.size() + " 台电脑，点击即可配对或连接");
            }

            @Override
            public void onError(String message) {
                if (attempt != generation) return;
                setBusy(false);
                statusText.setText("搜索失败：" + message);
            }
        });
    }

    private void onListItemClicked(int position) {
        if (mode == Mode.DISCOVER) {
            Peer peer = peers.get(position);
            if (peer.paired && prefs.token() != null) {
                connected(peer, prefs.token());
            } else {
                promptPairingCode(peer);
            }
            return;
        }

        Entry entry = entries.get(position);
        if (entry.directory) {
            browse(join(currentPath, entry.name));
        } else {
            download(entry);
        }
    }

    private void promptConnect() {
        generation++;
        setBusy(false);
        EditText input = new EditText(this);
        input.setHint("例如 192.168.1.2:47800");
        if (prefs.host() != null) input.setText(prefs.host() + ":" + prefs.port());
        new AlertDialog.Builder(this)
                .setTitle("手动填写电脑地址")
                .setMessage("请输入电脑 DroidLink 的局域网地址")
                .setView(input)
                .setPositiveButton("下一步", (dialog, which) -> {
                    String[] parts = input.getText().toString().trim().split(":", -1);
                    try {
                        if (parts.length != 2 || !validAddress(parts[0])) throw new NumberFormatException();
                        int number = Integer.parseInt(parts[1]);
                        if (number < 1 || number > 65535) throw new NumberFormatException();
                        promptPairingCode(new Peer(null, parts[0], number, false));
                    } catch (NumberFormatException ex) {
                        toast("请输入有效的电脑 IPv4 地址和端口");
                    }
                })
                .setNegativeButton("取消", null)
                .show();
    }

    private void promptPairingCode(Peer target) {
        EditText input = new EditText(this);
        input.setInputType(InputType.TYPE_CLASS_NUMBER);
        input.setHint("6 位数字");
        input.setTextSize(20);

        new AlertDialog.Builder(this)
                .setTitle("配对 " + (target.name == null ? "这台电脑" : target.name))
                .setMessage(target.key())
                .setView(input)
                .setPositiveButton("配对", (dialog, which) -> {
                    String code = input.getText().toString().trim();
                    if (code.length() != 6) {
                        toast("配对码应为 6 位数字");
                        return;
                    }
                    pair(target, code);
                })
                .setNegativeButton("取消", null)
                .show();
    }

    private void pair(Peer target, String code) {
        client.setRoute(wifi.route());
        int attempt = ++generation;
        setBusy(true);
        statusText.setText("正在配对 " + target.key() + "…");
        DiagnosticLog.event("开始配对");
        client.pair(target.host, target.port, code, android.os.Build.MODEL,
                new LanClient.Callback<LanClient.PairResult>() {
            @Override
            public void onSuccess(LanClient.PairResult result) {
                if (attempt != generation) return;
                if (pendingShare != null) {
                    pendingShare = null;
                    toast("已配对新电脑，请重新选择要分享的文件");
                } else {
                    toast("配对成功");
                }
                connected(new Peer(result.name, target.host, target.port, true), result.token);
            }

            @Override
            public void onError(String message) {
                if (attempt != generation) return;
                setBusy(false);
                statusText.setText("配对失败：" + message + "。连电脑热点时请检查电脑端「切换地址」。");
            }
        });
    }

    private void connected(Peer peer, String verifiedToken) {
        host = peer.host;
        port = peer.port;
        pcName = peer.name;
        token = verifiedToken;
        DiagnosticLog.event("已连接配对电脑");
        prefs.save(host, port, token, pcName);
        if (resumed && !isFinishing() && !isDestroyed()) {
            try { ensureKeepAlive(); }
            catch (RuntimeException ex) { DiagnosticLog.error("无法启动前台服务", ex); }
        }
        if (mode != Mode.FILES) currentPath = "";
        Intent share = pendingShare;
        pendingShare = null;
        if (share != null) {
            setIntent(new Intent());
            setBusy(false);
            if (handleIncomingShare(share)) return;
        }
        browse("");
    }

    private void browse(String path) {
        int attempt = ++generation;
        if (token == null) {
            discover();
            return;
        }

        statusText.setText("正在读取目录…");
        setBusy(true);

        client.list(host, port, token, path, new LanClient.Callback<List<Entry>>() {
            @Override
            public void onSuccess(List<Entry> value) {
                if (attempt != generation) return;
                setBusy(false);
                DiagnosticLog.event("读取目录成功");
                mode = Mode.FILES;
                currentPath = path;
                entries.clear();
                entries.addAll(value);
                adapter.notifyDataSetChanged();
                pathText.setText(pcName + " · 共享目录：" + (path.isEmpty() ? "/" : "/" + path));
                statusText.setText(value.isEmpty()
                        ? "目录是空的，可以点“上传文件”传一个上来"
                        : "共 " + value.size() + " 项 · 点目录进入，点文件下载");
                upButton.setEnabled(!path.isEmpty());
                uploadButton.setEnabled(true);
            }

            @Override
            public void onError(String message) {
                if (attempt != generation) return;
                setBusy(false);
                statusText.setText("读取失败：" + message + "。点刷新可重新连接。");

                if (message.contains("配对已失效")) {
                    token = null;
                    KeepAliveService.stop(MainActivity.this);
                    discover();
                }
            }
        });
    }

    private void download(Entry entry) {
        String remote = currentPath.isEmpty() ? entry.name : currentPath + "/" + entry.name;
        File part = new File(partDirectory(), entry.name + ".part");
        DownloadSink sink = DownloadSink.create(this, entry.name);
        long resumedFrom = part.length();

        setBusy(true);
        progress.setIndeterminate(false);
        progress.setProgress(0);
        progress.setVisibility(View.VISIBLE);
        statusText.setText(resumedFrom > 0
                ? "继续下载 " + entry.name + "（已有 " + formatSize(resumedFrom) + "）…"
                : "正在下载 " + entry.name + " …");

        DiagnosticLog.event("下载开始");
        client.download(host, port, token, remote, part,
                percent -> progress.setProgress(percent),
                new LanClient.Callback<Long>() {
                    @Override
                    public void onSuccess(Long value) {
                        try {
                            copyInto(part, sink);
                            DiagnosticLog.event("下载完成");
                            //noinspection ResultOfMethodCallIgnored
                            part.delete();
                            setBusy(false);
                            statusText.setText("已保存到 " + sink.displayPath());
                        } catch (Exception ex) {
                            setBusy(false);
                            statusText.setText("写入下载目录失败：" + ex.getMessage());
                        }
                    }

                    @Override
                    public void onError(String message) {
                        setBusy(false);
                        long kept = part.length();
                        statusText.setText(kept > 0
                                ? "下载中断：" + message + "（已保留 " + formatSize(kept) + "，再点一次可续传）"
                                : "下载失败：" + message);
                    }
                });
    }

    /** 把续传用的临时文件写入系统下载目录。 */
    private void copyInto(File part, DownloadSink sink) throws Exception {
        try (InputStream input = new java.io.FileInputStream(part);
             java.io.OutputStream output = sink.open()) {
            byte[] buffer = new byte[81920];
            int read;
            while ((read = input.read(buffer)) > 0) {
                output.write(buffer, 0, read);
            }
            output.flush();
        }

        sink.commit(part.length());
    }

    private File partDirectory() {
        File directory = new File(getCacheDir(), "dl");
        //noinspection ResultOfMethodCallIgnored
        directory.mkdirs();
        return directory;
    }

    private void pickFile() {
        if (token == null) {
            toast("请先配对");
            return;
        }

        Intent intent = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        intent.addCategory(Intent.CATEGORY_OPENABLE);
        intent.setType("*/*");
        externalActivity = true;
        startActivityForResult(intent, REQUEST_PICK_FILE);
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        externalActivity = false;

        if (requestCode == WifiAssist.REQUEST_PANEL) {
            autoConnect = true;
            return;
        }
        if (requestCode == REQUEST_EXPORT) {
            if (resultCode == RESULT_OK && data != null && data.getData() != null) exportLog(data.getData());
            return;
        }
        if (requestCode == REQUEST_SCAN) {
            String content = data == null ? null : data.getStringExtra(ScanActivity.RESULT);
            if (resultCode == ScanActivity.FAILED) {
                scannerError();
            } else if (resultCode != RESULT_OK || content == null) {
                DiagnosticLog.event("扫码取消或中断");
                statusText.setText("扫码已取消，可点「发现电脑」用六位码配对");
            } else if (!handlePairLink(new Intent(Intent.ACTION_VIEW, Uri.parse(content)))) {
                DiagnosticLog.event("二维码类型不匹配");
                statusText.setText("请扫描电脑 DroidLink 的局域网二维码");
            }
            return;
        }

        if (requestCode != REQUEST_PICK_FILE || resultCode != RESULT_OK ||
                data == null || data.getData() == null) {
            return;
        }

        Uri uri = data.getData();
        String name = queryName(uri);
        File cache = new File(getCacheDir(), name);

        try (InputStream input = getContentResolver().openInputStream(uri);
             FileOutputStream output = new FileOutputStream(cache)) {
            if (input == null) {
                throw new IllegalStateException("无法读取所选文件");
            }

            byte[] buffer = new byte[81920];
            int read;
            while ((read = input.read(buffer)) > 0) {
                output.write(buffer, 0, read);
            }
        } catch (Exception ex) {
            statusText.setText("读取本地文件失败：" + ex.getMessage());
            return;
        }

        upload(cache, name);
    }

    private void upload(File file, String name) {
        setBusy(true);
        progress.setIndeterminate(false);
        progress.setProgress(0);
        progress.setVisibility(View.VISIBLE);
        statusText.setText("正在上传 " + name + " …");

        DiagnosticLog.event("上传开始");
        client.upload(host, port, token, file, currentPath, name,
                percent -> progress.setProgress(percent),
                new LanClient.Callback<Long>() {
                    @Override
                    public void onSuccess(Long value) {
                        setBusy(false);
                        //noinspection ResultOfMethodCallIgnored
                        file.delete();
                        DiagnosticLog.event("上传完成");
                        statusText.setText("上传完成：" + name + "（" + formatSize(value) + "）");
                        browse(currentPath);
                    }

                    @Override
                    public void onError(String message) {
                        setBusy(false);
                        statusText.setText("上传失败：" + message);
                    }
                });
    }

    private void goUp() {
        if (currentPath.isEmpty()) {
            return;
        }

        int slash = currentPath.lastIndexOf('/');
        browse(slash < 0 ? "" : currentPath.substring(0, slash));
    }

    /** 配对成功后拉起前台服务，避免后台被系统回收。 */
    private void ensureKeepAlive() {
        if (android.os.Build.VERSION.SDK_INT >= 33 &&
                checkSelfPermission(android.Manifest.permission.POST_NOTIFICATIONS)
                        != android.content.pm.PackageManager.PERMISSION_GRANTED) {
            requestPermissions(
                    new String[]{android.Manifest.permission.POST_NOTIFICATIONS},
                    200);
        }

        KeepAliveService.start(this, pcName == null || pcName.isEmpty() ? "电脑" : pcName);
    }

    private String queryName(Uri uri) {
        String name = null;

        try (Cursor cursor = getContentResolver().query(uri, null, null, null, null)) {
            if (cursor != null && cursor.moveToFirst()) {
                int index = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (index >= 0) {
                    name = cursor.getString(index);
                }
            }
        } catch (Exception ignored) {
            // file:// 等 URI 不支持查询，走下面的路径解析
        }

        if (name == null || name.isEmpty()) {
            String path = uri.getLastPathSegment();
            if (path != null && !path.isEmpty()) {
                name = path;
            }
        }

        return name == null || name.isEmpty() ? "upload-" + System.currentTimeMillis() : name;
    }

    private void setBusy(boolean busy) {
        this.busy = busy;
        findViewById(R.id.wifiButton).setEnabled(!busy || mode == Mode.DISCOVER);
        scanButton.setEnabled(!busy);
        listView.setEnabled(!busy);
        upButton.setEnabled(!busy && mode == Mode.FILES && !currentPath.isEmpty());
        uploadButton.setEnabled(!busy && mode == Mode.FILES && token != null);
        discoverButton.setEnabled(!busy);
        connectButton.setEnabled(!busy);
        refreshButton.setEnabled(!busy);
        progress.setIndeterminate(busy);
        progress.setVisibility(busy ? View.VISIBLE : View.GONE);
    }

    private void toast(String message) {
        Toast.makeText(this, message, Toast.LENGTH_SHORT).show();
    }

    private static String join(String base, String name) {
        return base.isEmpty() ? name : base + "/" + name;
    }

    private static String formatSize(long bytes) {
        if (bytes < 1024) {
            return bytes + " B";
        }
        if (bytes < 1024 * 1024) {
            return String.format(java.util.Locale.CHINA, "%.1f KB", bytes / 1024.0);
        }
        if (bytes < 1024L * 1024 * 1024) {
            return String.format(java.util.Locale.CHINA, "%.1f MB", bytes / 1024.0 / 1024);
        }
        return String.format(java.util.Locale.CHINA, "%.2f GB", bytes / 1024.0 / 1024 / 1024);
    }

    private final class ListAdapter extends BaseAdapter {
        @Override
        public int getCount() {
            return mode == Mode.DISCOVER ? peers.size() : entries.size();
        }

        @Override
        public Object getItem(int position) {
            return mode == Mode.DISCOVER ? peers.get(position) : entries.get(position);
        }

        @Override
        public long getItemId(int position) {
            return position;
        }

        @Override
        public View getView(int position, View convertView, ViewGroup parent) {
            LinearLayout row;
            TextView title;
            TextView subtitle;

            if (convertView == null) {
                row = new LinearLayout(MainActivity.this);
                row.setOrientation(LinearLayout.VERTICAL);

                int padding = (int) (12 * getResources().getDisplayMetrics().density);
                row.setPadding(padding, padding, padding, padding);

                title = new TextView(MainActivity.this);
                title.setTextSize(15);

                subtitle = new TextView(MainActivity.this);
                subtitle.setTextSize(12);
                subtitle.setTextColor(0xFF808080);

                row.addView(title);
                row.addView(subtitle);
                row.setTag(new TextView[]{title, subtitle});
            } else {
                row = (LinearLayout) convertView;
                TextView[] views = (TextView[]) row.getTag();
                title = views[0];
                subtitle = views[1];
            }

            if (mode == Mode.DISCOVER) {
                Peer peer = peers.get(position);
                title.setText(peer.name);
                subtitle.setText(peer.host + ":" + peer.port +
                        (peer.paired ? " · 已配对" : " · 点击配对"));
            } else {
                Entry entry = entries.get(position);
                title.setText((entry.directory ? "📁 " : "📄 ") + entry.name);
                subtitle.setText(entry.directory
                        ? "目录"
                        : formatSize(entry.size) + " · " + entry.modifiedAt);
            }

            return row;
        }
    }
}
