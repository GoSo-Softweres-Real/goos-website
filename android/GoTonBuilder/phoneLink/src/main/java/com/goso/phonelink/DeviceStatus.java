package com.goso.phonelink;

import android.bluetooth.BluetoothAdapter;
import android.content.Context;
import android.content.Intent;
import android.content.IntentFilter;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.wifi.WifiInfo;
import android.net.wifi.WifiManager;
import android.os.BatteryManager;
import android.os.Build;
import android.provider.Settings;
import android.telephony.TelephonyManager;

final class DeviceStatus {
    int battery = -1;
    String wifi = "";
    String bluetooth = "";
    String carrier = "";
    String name = "";

    static DeviceStatus collect(Context c) {
        DeviceStatus s = new DeviceStatus();
        try {
            s.name = Build.MANUFACTURER + " " + Build.MODEL;
        } catch (Throwable t) { s.name = "Android phone"; }
        try {
            IntentFilter f = new IntentFilter(Intent.ACTION_BATTERY_CHANGED);
            Intent b = c.registerReceiver(null, f);
            if (b != null) {
                int level = b.getIntExtra(BatteryManager.EXTRA_LEVEL, -1);
                int scale = b.getIntExtra(BatteryManager.EXTRA_SCALE, 100);
                if (level >= 0 && scale > 0) s.battery = Math.round(level * 100f / scale);
            }
        } catch (Throwable ignored) {}
        try {
            WifiManager wm = (WifiManager) c.getApplicationContext().getSystemService(Context.WIFI_SERVICE);
            if (wm != null) {
                WifiInfo wi = wm.getConnectionInfo();
                String ssid = wi != null ? wi.getSSID() : null;
                if (ssid != null && !ssid.isEmpty() && !ssid.equals("<unknown ssid>")) {
                    if (ssid.startsWith("\"") && ssid.endsWith("\"") && ssid.length() > 2) ssid = ssid.substring(1, ssid.length() - 1);
                    s.wifi = ssid;
                }
            }
            ConnectivityManager cm = (ConnectivityManager) c.getSystemService(Context.CONNECTIVITY_SERVICE);
            if (s.wifi.isEmpty() && cm != null) {
                Network n = cm.getActiveNetwork();
                NetworkCapabilities cap = n != null ? cm.getNetworkCapabilities(n) : null;
                if (cap != null && cap.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) s.wifi = "Wi-Fi connected";
                else if (cap != null) s.wifi = "Mobile data";
                else s.wifi = "Offline";
            }
        } catch (Throwable ignored) {}
        try {
            BluetoothAdapter ba = BluetoothAdapter.getDefaultAdapter();
            boolean on = false;
            String bn = "";
            if (ba != null) {
                try { on = ba.isEnabled(); } catch (Throwable ignored) {}
                try { bn = ba.getName(); } catch (Throwable ignored) {}
            }
            if ((bn == null || bn.isEmpty())) {
                try { bn = Settings.Secure.getString(c.getContentResolver(), "bluetooth_name"); } catch (Throwable ignored) {}
            }
            int bOn = 0;
            try { bOn = Settings.Global.getInt(c.getContentResolver(), Settings.Global.BLUETOOTH_ON); } catch (Throwable ignored) {}
            if (on || bOn == 1) s.bluetooth = (bn == null || bn.isEmpty()) ? "Bluetooth ON" : bn + " (ON)";
            else s.bluetooth = "Off";
        } catch (Throwable ignored) { s.bluetooth = "Unknown"; }
        try {
            TelephonyManager tm = (TelephonyManager) c.getSystemService(Context.TELEPHONY_SERVICE);
            if (tm != null) {
                String op = tm.getNetworkOperatorName();
                if (op != null && !op.isEmpty()) s.carrier = op;
            }
        } catch (Throwable ignored) {}
        if (s.carrier == null || s.carrier.isEmpty()) s.carrier = "—";
        return s;
    }
}
