package com.goso.phonelink;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.graphics.Bitmap;
import android.graphics.PixelFormat;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.IBinder;
import android.util.Log;
import android.util.DisplayMetrics;
import android.view.Surface;

import androidx.annotation.Nullable;
import androidx.core.app.NotificationCompat;

import java.io.ByteArrayOutputStream;
import java.nio.ByteBuffer;
import java.util.concurrent.atomic.AtomicBoolean;

public class ScreenShareService extends Service {
    public static final String ACTION_START = "com.goso.phonelink.START_SCREEN";
    public static final String ACTION_STOP = "com.goso.phonelink.STOP_SCREEN";
    private static final String CHANNEL = "goos_screen_share";
    private static final int NOTIF_ID = 4312;

    private MediaProjection projection;
    private VirtualDisplay vd;
    private ImageReader reader;
    private HandlerThread thread;
    private Handler handler;
    private int width, height;
    private String base, token;
    private final AtomicBoolean uploading = new AtomicBoolean(false);
    private volatile boolean running = false;

    @Nullable
    @Override
    public IBinder onBind(Intent intent) { return null; }

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        try { return onStartCommandInner(intent, flags, startId); }
        catch (Throwable t) { Log.e("GoOSPhoneLink", "ScreenShare start failed", t); stopSelf(); running = false; return START_NOT_STICKY; }
    }

    private int onStartCommandInner(Intent intent, int flags, int startId) {
        if (intent == null) return START_NOT_STICKY;
        if (ACTION_STOP.equals(intent.getAction())) {
            stopSharing();
            stopSelf();
            return START_NOT_STICKY;
        }
        if (ACTION_START.equals(intent.getAction())) {
            int resultCode = intent.getIntExtra("resultCode", 0);
            Intent data = intent.getParcelableExtra("data");
            String host = intent.getStringExtra("host");
            int port = intent.getIntExtra("port", 47806);
            token = intent.getStringExtra("token");
            base = GoOsHttp.base(host, port);
            if (data == null || token == null || token.isEmpty()) {
                stopSelf();
                return START_NOT_STICKY;
            }
            startForegroundNow();
            startSharing(resultCode, data);
        }
        return START_STICKY;
    }

    private void startForegroundNow() {
        NotificationManager nm = (NotificationManager) getSystemService(Context.NOTIFICATION_SERVICE);
        if (Build.VERSION.SDK_INT >= 26) {
            NotificationChannel ch = new NotificationChannel(CHANNEL, "GoOS screen sharing", NotificationManager.IMPORTANCE_LOW);
            ch.setDescription("Shown while your phone screen is being shared to GoOS");
            if (nm != null) nm.createNotificationChannel(ch);
        }
        Notification n = new NotificationCompat.Builder(this, CHANNEL)
                .setContentTitle("Link To GoOS 1™")
                .setContentText("Sharing your screen with GoOS")
                .setSmallIcon(R.drawable.ic_launcher)
                .setOngoing(true)
                .build();
        if (Build.VERSION.SDK_INT >= 29) {
            startForeground(NOTIF_ID, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION);
        } else {
            startForeground(NOTIF_ID, n);
        }
    }

    private void startSharing(int resultCode, Intent data) {
        stopSharing();
        try {
            MediaProjectionManager mgr = (MediaProjectionManager) getSystemService(Context.MEDIA_PROJECTION_SERVICE);
            projection = mgr.getMediaProjection(resultCode, data);
            if (projection == null) { stopSelf(); return; }
            DisplayMetrics dm = getResources().getDisplayMetrics();
            width = dm.widthPixels;
            height = dm.heightPixels;
            int density = dm.densityDpi;
            thread = new HandlerThread("goos-screen-share");
            thread.start();
            handler = new Handler(thread.getLooper());
            reader = ImageReader.newInstance(width, height, PixelFormat.RGBA_8888, 2);
            projection.registerCallback(new MediaProjection.Callback() {
                @Override
                public void onStop() {
                    running = false;
                    cleanup();
                }
            }, handler);
            vd = projection.createVirtualDisplay("GoOSScreen", width, height, density,
                    DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, reader.getSurface(), null, handler);
            running = true;
            handler.postDelayed(this::captureLoop, 350);
        } catch (Throwable t) {
            running = false;
            cleanup();
            stopSelf();
        }
    }

    private void captureLoop() {
        if (!running || reader == null || handler == null) return;
        if (uploading.compareAndSet(false, true)) {
            Image img = null;
            try {
                img = reader.acquireLatestImage();
                if (img != null) uploadImage(img);
            } catch (Throwable ignored) {
            } finally {
                try { if (img != null) img.close(); } catch (Throwable ignored) {}
                uploading.set(false);
            }
        }
        if (running && handler != null) handler.postDelayed(this::captureLoop, 320);
    }

    private void uploadImage(Image img) {
        try {
            Image.Plane plane = img.getPlanes()[0];
            ByteBuffer buffer = plane.getBuffer();
            buffer.rewind();
            int pixelStride = plane.getPixelStride();
            int rowStride = plane.getRowStride();
            int rowPadding = rowStride - pixelStride * width;
            Bitmap padded = Bitmap.createBitmap(width + Math.max(0, rowPadding) / pixelStride, height, Bitmap.Config.ARGB_8888);
            padded.copyPixelsFromBuffer(buffer);
            Bitmap shot = Bitmap.createBitmap(padded, 0, 0, width, height);
            int maxW = 960;
            if (shot.getWidth() > maxW) {
                int nh = Math.max(1, (int) (shot.getHeight() * (maxW / (float) shot.getWidth())));
                Bitmap scaled = Bitmap.createScaledBitmap(shot, maxW, nh, true);
                shot.recycle();
                shot = scaled;
            }
            ByteArrayOutputStream bos = new ByteArrayOutputStream();
            shot.compress(Bitmap.CompressFormat.JPEG, 55, bos);
            shot.recycle();
            padded.recycle();
            GoOsHttp.postBytes(base + "/screen?token=" + GoOsHttp.enc(token), bos.toByteArray(), "image/jpeg", 4000);
        } catch (Throwable ignored) {}
    }

    private void stopSharing() {
        running = false;
        cleanup();
    }

    private void cleanup() {
        try { if (vd != null) vd.release(); } catch (Throwable ignored) {}
        vd = null;
        try { if (reader != null) reader.close(); } catch (Throwable ignored) {}
        reader = null;
        try { if (projection != null) projection.stop(); } catch (Throwable ignored) {}
        projection = null;
        if (thread != null) {
            try { thread.quitSafely(); } catch (Throwable ignored) {}
            thread = null;
        }
        handler = null;
    }

    @Override
    public void onDestroy() {
        stopSharing();
        super.onDestroy();
    }
}
