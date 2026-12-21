/* GoOS SDK for apps and games - works in the GoOS frame (WebView2), legacy browser and normal browsers */
(function (global) {
  "use strict";
  var script = document.currentScript;
  var src = (script && script.getAttribute("src")) || "";
  var folder = "";
  try {
    var u = new URL(src, global.location && global.location.href ? global.location.href : "http://localhost/");
    var parts = u.pathname.split("/");
    parts.pop();
    folder = parts[parts.length - 1] || "";
  } catch (e) { folder = ""; }
  var pkgId = (global.GOOS_APP_ID || folder || "package").replace(/[^A-Za-z0-9_.-]/g, "");
  var prefix = "goos:" + pkgId + ":";
  var hasWebView = !!(global.chrome && global.chrome.webview && global.chrome.webview.postMessage);

  function post(msg) {
    if (!hasWebView) return false;
    try { global.chrome.webview.postMessage(msg); return true; } catch (e) { return false; }
  }
  function read(key, fallback) {
    try {
      var raw = global.localStorage.getItem(prefix + key);
      if (raw === null || raw === undefined) return fallback;
      return JSON.parse(raw);
    } catch (e) { return fallback; }
  }

  var GoOS = {
    id: pkgId,
    theme: { blue: "#2563EB", lightBlue: "#3B82F6", purple: "#7C3AED", lightPurple: "#8B5CF6", dark: "#0A1030" },
    ready: function (fn) {
      if (typeof fn === "function") {
        if (global.document && global.document.readyState === "loading")
          global.document.addEventListener("DOMContentLoaded", fn);
        else fn();
      }
      return GoOS;
    },
    data: {
      get: function (key, fallback) { return read(key, fallback); },
      set: function (key, value) {
        try { global.localStorage.setItem(prefix + key, JSON.stringify(value)); } catch (e) {}
        post({ goos: "dataSet", id: pkgId, key: key, value: value });
        return value;
      },
      remove: function (key) {
        try { global.localStorage.removeItem(prefix + key); } catch (e) {}
        post({ goos: "dataRemove", id: pkgId, key: key });
      },
      keys: function () {
        var out = [];
        try {
          for (var i = 0; i < global.localStorage.length; i++) {
            var k = global.localStorage.key(i);
            if (k && k.indexOf(prefix) === 0) out.push(k.substring(prefix.length));
          }
        } catch (e) {}
        return out;
      }
    },
    setTitle: function (text) {
      try { global.document.title = text; } catch (e) {}
      post({ goos: "setTitle", title: text });
    },
    openApp: function (name) { return post({ goos: "openApp", name: name }); },
    close: function () { return post({ goos: "close" }); }
  };

  global.GoOS = GoOS;
})(typeof window !== "undefined" ? window : this);
