package com.goso.goton;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.hardware.usb.UsbManager;

public class UsbAttachReceiver extends BroadcastReceiver {
    @Override
    public void onReceive(Context context, Intent intent) {
        if (intent == null || intent.getAction() == null) return;
        String action = intent.getAction();
        if (UsbManager.ACTION_USB_DEVICE_ATTACHED.equals(action)
                || Intent.ACTION_MEDIA_MOUNTED.equals(action)
                || "android.hardware.usb.action.USB_STATE".equals(action)) {
            Intent i = new Intent(context, GoOSDesktopActivity.class);
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP);
            context.startActivity(i);
        } else if (UsbManager.ACTION_USB_DEVICE_DETACHED.equals(action)
                || Intent.ACTION_MEDIA_REMOVED.equals(action)
                || Intent.ACTION_MEDIA_BAD_REMOVAL.equals(action)
                || Intent.ACTION_MEDIA_EJECT.equals(action)) {
            // Close GoOS by bringing main to front with finish signal
            Intent i = new Intent(context, MainActivity.class);
            i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TOP | Intent.FLAG_ACTIVITY_SINGLE_TOP);
            i.putExtra("close_goos", true);
            context.startActivity(i);
        }
    }
}
