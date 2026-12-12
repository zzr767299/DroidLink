package com.droidlink.companion;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.NetworkRequest;
import android.net.wifi.WifiManager;
import android.net.wifi.WifiNetworkSuggestion;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.text.InputType;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.Toast;

import java.io.IOException;
import java.net.DatagramSocket;
import java.net.HttpURLConnection;
import java.net.URL;
import java.util.Collections;

/** Observe Wi-Fi even if cellular is the default Internet route. No location or scan permission. */
final class WifiAssist {
    static final int REQUEST_PANEL = 1010;
    private final Activity activity;
    private final WifiManager wifi;
    private final ConnectivityManager connectivity;
    private final Handler main = new Handler(Looper.getMainLooper());
    private final Runnable changed;
    private boolean listening;
    private Network network;

    private final ConnectivityManager.NetworkCallback callback = new ConnectivityManager.NetworkCallback() {
        @Override public void onAvailable(Network value) {
            if (!listening || value.equals(network)) return;
            network = value;
            DiagnosticLog.event("Wi-Fi 已连接");
            main.removeCallbacks(changed);
            main.postDelayed(changed, 500);
        }

        @Override public void onLost(Network value) {
            if (!listening || !value.equals(network)) return;
            network = null;
            DiagnosticLog.event("Wi-Fi 已断开");
            main.removeCallbacks(changed);
            main.post(changed);
        }
    };

    WifiAssist(Activity activity, Runnable changed) {
        this.activity = activity;
        this.changed = changed;
        wifi = activity.getApplicationContext().getSystemService(WifiManager.class);
        connectivity = activity.getSystemService(ConnectivityManager.class);
    }

    void start() {
        if (listening || connectivity == null) return;
        try {
            network = null;
            for (Network candidate : connectivity.getAllNetworks()) {
                NetworkCapabilities caps = connectivity.getNetworkCapabilities(candidate);
                if (caps != null && caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)
                        && caps.hasCapability(NetworkCapabilities.NET_CAPABILITY_NOT_VPN)) {
                    network = candidate;
                    break;
                }
            }
            connectivity.registerNetworkCallback(new NetworkRequest.Builder()
                    .addTransportType(NetworkCapabilities.TRANSPORT_WIFI).build(), callback, main);
            listening = true;
        } catch (RuntimeException ex) {
            DiagnosticLog.error("Wi-Fi 监听失败", ex);
        }
    }

    void stop() {
        main.removeCallbacks(changed);
        if (!listening) return;
        listening = false;
        try {
            connectivity.unregisterNetworkCallback(callback);
        } catch (RuntimeException ex) {
            DiagnosticLog.error("停止 Wi-Fi 监听失败", ex);
        }
    }

    boolean disabled() {
        try {
            return wifi != null && wifi.getWifiState() == WifiManager.WIFI_STATE_DISABLED;
        } catch (RuntimeException ex) {
            DiagnosticLog.error("查询 Wi-Fi 失败", ex);
            return false;
        }
    }

    boolean connected() { return network != null; }

    LanClient.Route route() {
        final Network selected = network;
        if (selected == null) return null;
        return new LanClient.Route() {
            public void bind(DatagramSocket socket) throws IOException { selected.bindSocket(socket); }
            public HttpURLConnection open(URL url) throws IOException {
                return (HttpURLConnection) selected.openConnection(url);
            }
        };
    }

    boolean requestWifi(boolean automatic) {
        if (automatic && Build.VERSION.SDK_INT < 29 && wifi != null) {
            try {
                if (wifi.setWifiEnabled(true)) {
                    DiagnosticLog.event("请求开启 Wi-Fi");
                    return false;
                }
            } catch (RuntimeException e) {
                DiagnosticLog.error("请求 Wi-Fi 开关失败", e);
            }
        }
        if (Build.VERSION.SDK_INT >= 29 && open(Settings.Panel.ACTION_WIFI)) return true;
        return open(Settings.ACTION_WIFI_SETTINGS);
    }

    private boolean open(String action) {
        try {
            activity.startActivityForResult(new Intent(action), REQUEST_PANEL);
            DiagnosticLog.event("已打开系统 Wi-Fi 面板");
            return true;
        } catch (RuntimeException e) {
            DiagnosticLog.error("系统 Wi-Fi 面板不可用", e);
            return false;
        }
    }

    void menu(Runnable openPanel) {
        if (Build.VERSION.SDK_INT < 29) {
            openPanel.run();
            return;
        }
        new AlertDialog.Builder(activity).setTitle("Wi-Fi 连接")
                .setMessage("已保存的网络由系统自动选择。也可添加多组常用 WPA2 热点，允许系统在可用时自动连接。")
                .setPositiveButton("系统 Wi-Fi", (d, w) -> openPanel.run())
                .setNeutralButton("添加热点", (d, w) -> addHotspot())
                .setNegativeButton("清除建议", (d, w) -> new AlertDialog.Builder(activity)
                        .setMessage("清除 DroidLink 提交的所有热点建议？当前连接可能断开，系统已保存的网络不受影响。")
                        .setPositiveButton("清除", (a, b) -> update(null, null))
                        .setNegativeButton("取消", null).show())
                .show();
    }

    @android.annotation.TargetApi(29)
    private void addHotspot() {
        LinearLayout inputs = new LinearLayout(activity);
        inputs.setOrientation(LinearLayout.VERTICAL);
        int padding = (int)(20 * activity.getResources().getDisplayMetrics().density);
        inputs.setPadding(padding, 0, padding, 0);
        EditText ssid = new EditText(activity);
        ssid.setSingleLine();
        ssid.setHint("热点名称（SSID）");
        EditText password = new EditText(activity);
        password.setHint("WPA2 密码");
        password.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        password.setSaveEnabled(false);
        inputs.addView(ssid);
        inputs.addView(password);
        new AlertDialog.Builder(activity).setTitle("添加常用热点")
                .setMessage("交给安卓保存和选择。首次添加请允许网络建议。DroidLink 不保存密码。")
                .setView(inputs)
                .setPositiveButton("提交", (d, w) -> update(ssid.getText().toString(), password.getText().toString()))
                .setNegativeButton("取消", null).show();
    }

    @android.annotation.TargetApi(29)
    private void update(String name, String password) {
        try {
            int result;
            if (name == null) {
                result = wifi.removeNetworkSuggestions(Collections.emptyList());
            } else {
                WifiNetworkSuggestion suggestion = new WifiNetworkSuggestion.Builder()
                        .setSsid(name).setWpa2Passphrase(password).build();
                result = wifi.addNetworkSuggestions(Collections.singletonList(suggestion));
            }
            DiagnosticLog.event("Wi-Fi 建议提交状态 " + result);
            Toast.makeText(activity, result == WifiManager.STATUS_NETWORK_SUGGESTIONS_SUCCESS
                    ? (name == null ? "已清除热点建议" : "已提交给系统，是否连接由安卓决定")
                    : "提交失败，请检查系统 Wi-Fi 控制权限（" + result + "）", Toast.LENGTH_LONG).show();
        } catch (RuntimeException ex) {
            DiagnosticLog.error("修改热点建议失败", ex);
            Toast.makeText(activity, "请检查热点名称、密码和 Wi-Fi 权限", Toast.LENGTH_LONG).show();
        }
    }
}
