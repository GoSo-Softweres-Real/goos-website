package com.goso.phonelink;

import android.content.Context;
import android.content.SharedPreferences;

final class PhonePrefs {
    private static final String FILE = "goos_phone_link";
    private PhonePrefs() {}

    static SharedPreferences get(Context c) {
        return c.getSharedPreferences(FILE, Context.MODE_PRIVATE);
    }
    static String host(Context c) { return get(c).getString("host", ""); }
    static int port(Context c) { return get(c).getInt("port", 47806); }
    static String token(Context c) { return get(c).getString("token", ""); }
    static String code(Context c) { return get(c).getString("code", ""); }
    static boolean paired(Context c) { return !token(c).isEmpty() && !host(c).isEmpty(); }
    static void save(Context c, String host, int port, String code, String token) {
        get(c).edit().putString("host", host).putInt("port", port).putString("code", code).putString("token", token).apply();
    }
    static void saveToken(Context c, String token) { get(c).edit().putString("token", token).apply(); }
}
