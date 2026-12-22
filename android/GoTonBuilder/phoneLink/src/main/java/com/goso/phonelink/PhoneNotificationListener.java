package com.goso.phonelink;

import android.app.Notification;
import android.os.Bundle;
import android.service.notification.NotificationListenerService;
import android.service.notification.StatusBarNotification;

import org.json.JSONObject;

import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

public class PhoneNotificationListener extends NotificationListenerService {
    @Override public void onListenerConnected() { super.onListenerConnected(); }
    @Override public void onListenerDisconnected() { super.onListenerDisconnected(); }
    private static final String MESSENGER = "com.facebook.orca";

    @Override
    public void onNotificationPosted(StatusBarNotification sbn) {
        try {
            if (sbn == null || sbn.getNotification() == null) return;
            String pkg = sbn.getPackageName();
            if (!MESSENGER.equals(pkg)) return;
            if (!PhonePrefs.paired(this)) return;
            Notification n = sbn.getNotification();
            Bundle extras = n.extras;
            String title = extras != null ? stringOf(extras.getCharSequence(Notification.EXTRA_TITLE)) : "";
            String text = extras != null ? stringOf(extras.getCharSequence(Notification.EXTRA_TEXT)) : "";
            String big = extras != null ? stringOf(extras.getCharSequence(Notification.EXTRA_BIG_TEXT)) : "";
            String sub = extras != null ? stringOf(extras.getCharSequence(Notification.EXTRA_SUB_TEXT)) : "";
            if (!big.isEmpty()) text = big;
            if (title.isEmpty() && text.isEmpty()) return;
            String time = new SimpleDateFormat("HH:mm", Locale.US).format(new Date());
            String host = PhonePrefs.host(this);
            int port = PhonePrefs.port(this);
            String token = PhonePrefs.token(this);
            final String fTitle = title, fText = text, fSub = sub, fTime = time;
            new Thread(() -> {
                try {
                    JSONObject body = new JSONObject();
                    body.put("app", "Meta Messenger");
                    body.put("title", fSub.isEmpty() ? fTitle : fTitle + " (" + fSub + ")");
                    body.put("text", fText);
                    body.put("time", fTime);
                    GoOsHttp.postJson(GoOsHttp.base(host, port) + "/message?token=" + GoOsHttp.enc(token), body, 6000);
                } catch (Throwable ignored) {}
            }).start();
        } catch (Throwable ignored) {}
    }

    private static String stringOf(CharSequence cs) {
        return cs == null ? "" : cs.toString();
    }
}
