package com.droidlink.companion;

import android.content.Context;
import android.content.SharedPreferences;

/** 保存配对结果，避免每次打开都重新配对。 */
public final class Prefs {
    private static final String FILE = "droidlink";
    private static final String KEY_HOST = "host";
    private static final String KEY_PORT = "port";
    private static final String KEY_TOKEN = "token";
    private static final String KEY_NAME = "pcName";

    private final SharedPreferences prefs;

    public Prefs(Context context) {
        prefs = context.getSharedPreferences(FILE, Context.MODE_PRIVATE);
    }

    public String host() {
        return prefs.getString(KEY_HOST, null);
    }

    public int port() {
        return prefs.getInt(KEY_PORT, 0);
    }

    public String token() {
        return prefs.getString(KEY_TOKEN, null);
    }

    public String pcName() {
        return prefs.getString(KEY_NAME, null);
    }

    public void save(String host, int port, String token, String pcName) {
        prefs.edit()
                .putString(KEY_HOST, host)
                .putInt(KEY_PORT, port)
                .putString(KEY_TOKEN, token)
                .putString(KEY_NAME, pcName)
                .apply();
    }

    public void clear() {
        prefs.edit().clear().apply();
    }
}
