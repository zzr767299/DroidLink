package com.droidlink.companion;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/** Bounded, app-private event log. Callers supply event labels, never user data or URLs. */
final class DiagnosticLog {
    static final int LIMIT = 256 * 1024;
    private static File current;
    private static File previous;

    static synchronized void init(File directory) {
        current = new File(directory, "events.txt");
        previous = new File(directory, "events.previous.txt");
    }

    static void event(String label) {
        write(label, null, false);
    }

    static void error(String label, Throwable ex) {
        write(label, ex, false);
    }

    static void crash(Throwable ex) {
        write("FATAL 未捕获异常", ex, true);
    }

    private static synchronized void write(String label, Throwable ex, boolean flush) {
        if (current == null) return;
        try {
            String time = new SimpleDateFormat("yyyy-MM-dd HH:mm:ss.SSS Z", Locale.ROOT).format(new Date());
            StringBuilder text = new StringBuilder(time).append("  ").append(label).append('\n');
            // Exception messages can contain file paths, QR payloads and network credentials.
            for (int depth = 0; ex != null && depth < 6; depth++, ex = ex.getCause()) {
                text.append(depth == 0 ? "  " : "  caused by ").append(ex.getClass().getName()).append('\n');
                StackTraceElement[] frames = ex.getStackTrace();
                for (int i = 0; i < Math.min(frames.length, 32); i++)
                    text.append("    at ").append(frames[i]).append('\n');
            }
            byte[] bytes = text.toString().getBytes(StandardCharsets.UTF_8);
            if (current.length() + bytes.length > LIMIT) {
                if (previous.exists() && !previous.delete()) return;
                if (!current.renameTo(previous)) return;
            }
            try (FileOutputStream output = new FileOutputStream(current, true)) {
                output.write(bytes);
                if (flush) output.getFD().sync();
            }
        } catch (IOException | RuntimeException ignored) {
            // Diagnostics must never stop a transfer or mask the original crash.
        }
    }

    static synchronized void export(OutputStream out, String header) throws IOException {
        if (out == null) throw new IOException("无法写入目标");
        out.write(("\uFEFF" + header + "\n\n").getBytes(StandardCharsets.UTF_8));
        byte[] buffer = new byte[8192];
        for (File file : new File[]{previous, current}) {
            if (file == null || !file.exists()) continue;
            try (FileInputStream input = new FileInputStream(file)) {
                int count;
                while ((count = input.read(buffer)) > 0) out.write(buffer, 0, count);
            }
        }
        out.flush();
    }

    static synchronized boolean clear() {
        boolean ok = !previous.exists() || previous.delete();
        return (!current.exists() || current.delete()) && ok;
    }
}
