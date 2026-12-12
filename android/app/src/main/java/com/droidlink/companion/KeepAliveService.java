package com.droidlink.companion;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.IBinder;

/**
 * 常驻前台服务：配对成功后启动，让 DroidLink 在后台保持存活。
 * 没有它，小米/HyperOS 等系统会在切到后台几分钟内回收进程。
 */
public final class KeepAliveService extends Service {

    private static final String CHANNEL_ID = "droidlink_keepalive";
    private static final int NOTIFICATION_ID = 4701;
    private static final String EXTRA_PEER = "peer";

    public static void start(Context context, String peerName) {
        Intent intent = new Intent(context, KeepAliveService.class);
        intent.putExtra(EXTRA_PEER, peerName == null ? "电脑" : peerName);

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
            context.startForegroundService(intent);
        } else {
            context.startService(intent);
        }
    }

    public static void stop(Context context) {
        context.stopService(new Intent(context, KeepAliveService.class));
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        String peer = intent == null ? null : intent.getStringExtra(EXTRA_PEER);
        if (peer == null || peer.isEmpty()) {
            peer = "电脑";
        }

        createChannel();
        Notification notification = buildNotification(peer);

        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            startForeground(NOTIFICATION_ID, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC);
        } else {
            startForeground(NOTIFICATION_ID, notification);
        }

        return START_STICKY;
    }

    private void createChannel() {
        NotificationManager manager = getSystemService(NotificationManager.class);
        if (manager == null) {
            return;
        }

        if (manager.getNotificationChannel(CHANNEL_ID) != null) {
            return;
        }

        NotificationChannel channel = new NotificationChannel(
                CHANNEL_ID,
                "DroidLink 连接",
                NotificationManager.IMPORTANCE_LOW);
        channel.setDescription("保持与电脑的局域网连接");
        channel.setShowBadge(false);
        manager.createNotificationChannel(channel);
    }

    private Notification buildNotification(String peer) {
        Intent open = new Intent(this, MainActivity.class);
        open.setFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP);

        PendingIntent pending = PendingIntent.getActivity(
                this,
                0,
                open,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);

        return new Notification.Builder(this, CHANNEL_ID)
                .setContentTitle("DroidLink 已连接")
                .setContentText(peer + " · 局域网通道保持中")
                .setSmallIcon(android.R.drawable.stat_notify_sync)
                .setOngoing(true)
                .setContentIntent(pending)
                .build();
    }
}
