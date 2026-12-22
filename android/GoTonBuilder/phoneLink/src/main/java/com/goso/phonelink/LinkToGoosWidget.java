package com.goso.phonelink;

import android.app.PendingIntent;
import android.appwidget.AppWidgetManager;
import android.appwidget.AppWidgetProvider;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.widget.RemoteViews;

public class LinkToGoosWidget extends AppWidgetProvider {
    public static final String ACTION_REFRESH = "com.goso.phonelink.action.WIDGET_REFRESH";

    @Override
    public void onUpdate(Context context, AppWidgetManager appWidgetManager, int[] appWidgetIds) {
        for (int appWidgetId : appWidgetIds) {
            updateAppWidget(context, appWidgetManager, appWidgetId);
        }
    }

    @Override
    public void onReceive(Context context, Intent intent) {
        super.onReceive(context, intent);
        if (ACTION_REFRESH.equals(intent.getAction()) || Intent.ACTION_BOOT_COMPLETED.equals(intent.getAction())) {
            AppWidgetManager mgr = AppWidgetManager.getInstance(context);
            int[] ids = mgr.getAppWidgetIds(new ComponentName(context, LinkToGoosWidget.class));
            for (int id : ids) updateAppWidget(context, mgr, id);
        }
    }

    static void updateAppWidget(Context context, AppWidgetManager appWidgetManager, int appWidgetId) {
        RemoteViews views = new RemoteViews(context.getPackageName(), R.layout.widget_link_to_goos);

        boolean paired = PhonePrefs.paired(context);
        String host = PhonePrefs.host(context);
        int port = PhonePrefs.port(context);
        String status = paired ? ("Paired to " + host + ":" + port) : "Not paired. Tap Open to set up.";
        views.setTextViewText(R.id.widgetTitle, "Link To GoOS 1™");
        views.setTextViewText(R.id.widgetStatus, status);

        Intent openIntent = new Intent(context, MainActivity.class);
        openIntent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent openPi = PendingIntent.getActivity(context, 100, openIntent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        views.setOnClickPendingIntent(R.id.widgetOpenBtn, openPi);
        views.setOnClickPendingIntent(R.id.widgetRoot, openPi);

        Intent remoteIntent = new Intent(context, RemoteDesktopActivity.class);
        remoteIntent.setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP);
        PendingIntent remotePi = PendingIntent.getActivity(context, 101, remoteIntent,
                PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_IMMUTABLE);
        views.setOnClickPendingIntent(R.id.widgetRemoteBtn, remotePi);

        appWidgetManager.updateAppWidget(appWidgetId, views);
    }

    public static void requestRefresh(Context context) {
        try {
            Intent i = new Intent(context, LinkToGoosWidget.class);
            i.setAction(ACTION_REFRESH);
            context.sendBroadcast(i);
        } catch (Throwable ignored) {}
    }
}
