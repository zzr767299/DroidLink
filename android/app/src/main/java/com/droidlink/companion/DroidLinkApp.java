package com.droidlink.companion;

import android.app.ActivityManager;
import android.app.Application;
import android.app.ApplicationExitInfo;
import android.os.Build;

import java.util.List;

public final class DroidLinkApp extends Application {
    @Override public void onCreate() {
        super.onCreate();
        DiagnosticLog.init(getFilesDir());
        Thread.UncaughtExceptionHandler fallback = Thread.getDefaultUncaughtExceptionHandler();
        Thread.setDefaultUncaughtExceptionHandler((thread, failure) -> {
            try {
                DiagnosticLog.crash(failure);
            } finally {
                if (fallback != null) fallback.uncaughtException(thread, failure);
                else android.os.Process.killProcess(android.os.Process.myPid());
            }
        });
        DiagnosticLog.event("启动 " + deviceInfo());
        if (Build.VERSION.SDK_INT >= 30) {
            try {
                List<ApplicationExitInfo> exits = getSystemService(ActivityManager.class)
                        .getHistoricalProcessExitReasons(getPackageName(), 0, 1);
                if (!exits.isEmpty()) {
                    ApplicationExitInfo last = exits.get(0);
                    DiagnosticLog.event("上次退出 reason=" + last.getReason() + " status=" + last.getStatus()
                            + " time=" + new java.util.Date(last.getTimestamp()));
                }
            } catch (RuntimeException ex) {
                DiagnosticLog.error("无法获取上次退出原因", ex);
            }
        }
    }

    static String deviceInfo() {
        return "DroidLink " + BuildConfig.VERSION_NAME + " | " + Build.MANUFACTURER + " "
                + Build.MODEL + " | Android " + Build.VERSION.RELEASE + " (API " + Build.VERSION.SDK_INT + ")";
    }
}
