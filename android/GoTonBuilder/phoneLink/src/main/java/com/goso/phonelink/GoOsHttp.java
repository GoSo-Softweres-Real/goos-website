package com.goso.phonelink;

import org.json.JSONObject;

import java.io.BufferedInputStream;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.nio.charset.StandardCharsets;

final class GoOsHttp {
    private GoOsHttp() {}

    static String base(String host, int port) {
        String h = host == null ? "" : host.trim();
        if (h.startsWith("http://")) h = h.substring(7);
        if (h.startsWith("https://")) h = h.substring(8);
        int slash = h.indexOf('/');
        if (slash >= 0) h = h.substring(0, slash);
        return "http://" + h + ":" + port;
    }

    static String enc(String s) {
        try { return URLEncoder.encode(s == null ? "" : s, "UTF-8"); } catch (Exception e) { return ""; }
    }

    static String request(String url, String method, byte[] body, String contentType, int timeoutMs) throws Exception {
        HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
        c.setConnectTimeout(timeoutMs);
        c.setReadTimeout(timeoutMs);
        c.setRequestMethod(method);
        c.setUseCaches(false);
        if (body != null) {
            c.setDoOutput(true);
            c.setFixedLengthStreamingMode(body.length);
            if (contentType != null) c.setRequestProperty("Content-Type", contentType);
            try (OutputStream os = c.getOutputStream()) { os.write(body); }
        }
        int code = c.getResponseCode();
        InputStream is = code >= 400 ? c.getErrorStream() : c.getInputStream();
        String response = "";
        if (is != null) {
            try (InputStream in = new BufferedInputStream(is)) {
                ByteArrayOutputStream bos = new ByteArrayOutputStream();
                byte[] buf = new byte[4096];
                int n;
                while ((n = in.read(buf)) > 0) bos.write(buf, 0, n);
                response = bos.toString("UTF-8");
            }
        }
        c.disconnect();
        if (code >= 400) throw new Exception("HTTP " + code + ": " + response);
        return response;
    }

    static JSONObject postJson(String url, JSONObject json, int timeoutMs) throws Exception {
        String res = request(url, "POST", json.toString().getBytes(StandardCharsets.UTF_8), "application/json", timeoutMs);
        return res.isEmpty() ? new JSONObject() : new JSONObject(res);
    }

    static JSONObject getJson(String url, int timeoutMs) throws Exception {
        String res = request(url, "GET", null, null, timeoutMs);
        return res.isEmpty() ? new JSONObject() : new JSONObject(res);
    }

    static JSONObject postBytes(String url, byte[] bytes, String contentType, int timeoutMs) throws Exception {
        String res = request(url, "POST", bytes, contentType, timeoutMs);
        return res.isEmpty() ? new JSONObject() : new JSONObject(res);
    }

    static byte[] getBytes(String url, int timeoutMs) throws Exception {
        HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
        c.setConnectTimeout(timeoutMs);
        c.setReadTimeout(timeoutMs);
        c.setUseCaches(false);
        int code = c.getResponseCode();
        if (code >= 400) { c.disconnect(); throw new Exception("HTTP " + code); }
        ByteArrayOutputStream bos = new ByteArrayOutputStream();
        try (InputStream in = new BufferedInputStream(c.getInputStream())) {
            byte[] buf = new byte[8192];
            int n;
            while ((n = in.read(buf)) > 0) bos.write(buf, 0, n);
        }
        c.disconnect();
        return bos.toByteArray();
    }
}
