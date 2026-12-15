#!/usr/bin/env python3
"""
GoOS Portable Launcher
GoSo Softwares - Portable (non-bootable) USB launcher for GoOS/GoTon.

Runs on Windows or Linux host. Stores all data on the USB under data/.
No installation, no boot, no system changes.
"""
from __future__ import annotations

import json
import os
import platform
import shlex
import subprocess
import sys
import datetime
from pathlib import Path

APP_NAME = "GoOS Portable"
VENDOR = "GoSo Softwares"
VERSION = "1.0.0"

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent              # GoOS-Portable/
DATA_DIR = ROOT / "data"
CONFIG_PATH = DATA_DIR / "config.json"
LIBRARY_PATH = DATA_DIR / "library.json"
LOGS_DIR = DATA_DIR / "logs"
DEFAULT_CONFIG_PATH = HERE / "config.json"


def ensure_data():
    DATA_DIR.mkdir(parents=True, exist_ok=True)
    LOGS_DIR.mkdir(parents=True, exist_ok=True)
    (DATA_DIR / "profiles").mkdir(parents=True, exist_ok=True)
    if not CONFIG_PATH.exists():
        if DEFAULT_CONFIG_PATH.exists():
            CONFIG_PATH.write_text(DEFAULT_CONFIG_PATH.read_text(encoding="utf-8"), encoding="utf-8")
        else:
            CONFIG_PATH.write_text(json.dumps(default_config(), indent=2), encoding="utf-8")
    if not LIBRARY_PATH.exists():
        LIBRARY_PATH.write_text(json.dumps({"games": []}, indent=2), encoding="utf-8")


def default_config():
    return {
        "version": VERSION,
        "name": APP_NAME,
        "vendor": VENDOR,
        "goton": {
            "version": "1.0.5",
            "path": "",
            "use_dxvk": True,
            "use_vkd3d": True,
            "esync": True,
            "fsync": True,
            "gamescope": False,
            "mangohud": False,
            "prefix": ""
        },
        "runner": {
            "default": "auto",
            "steam_path": "",
            "wine_path": "",
            "custom_command": ""
        },
        "ui": {"theme": "dark", "show_sidebar": True}
    }


def load_json(path: Path, fallback):
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except Exception:
        return fallback


def save_json(path: Path, data):
    path.write_text(json.dumps(data, indent=2, ensure_ascii=False), encoding="utf-8")


def log(msg: str):
    ensure_data()
    ts = datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    line = f"[{ts}] {msg}"
    print(line)
    try:
        with (LOGS_DIR / "launcher.log").open("a", encoding="utf-8") as f:
            f.write(line + "\n")
    except Exception:
        pass


def is_windows():
    return os.name == "nt"


def open_path(path: str):
    p = Path(path)
    target = str(p if not p.exists() else p)
    if is_windows():
        os.startfile(target)  # type: ignore[attr-defined]
    elif sys.platform == "darwin":
        subprocess.Popen(["open", target])
    else:
        subprocess.Popen(["xdg-open", target])


def which(name: str) -> str | None:
    from shutil import which as _which
    return _which(name)


def resolve_goton(config: dict) -> str | None:
    goton = config.get("goton", {})
    path = (goton.get("path") or "").strip()
    if path:
        p = Path(path)
        if p.is_file():
            return str(p)
        # maybe a directory containing goton
        cand = p / "goton"
        if cand.is_file():
            return str(cand)
        cand = p / "dist" / "goton"
        if cand.is_file():
            return str(cand)
    # look relative to USB (portable bundle)
    for cand in [ROOT / "goton" / "goton", ROOT / "goton" / "dist" / "goton", ROOT.parent / "goton" / "dist" / "goton"]:
        if cand.is_file():
            return str(cand)
    # system
    return which("goton")


def build_launch_command(game: dict, config: dict) -> tuple[list[str] | None, dict, str]:
    """Return (command, env, display_string). command None means cannot launch."""
    runner = (game.get("runner") or config.get("runner", {}).get("default") or "auto").lower()
    game_path = (game.get("path") or "").strip()
    args = (game.get("args") or "").strip()
    arg_list = shlex.split(args, posix=not is_windows()) if args else []

    env = os.environ.copy()
    goton_cfg = config.get("goton", {})
    env["GOTON_USE_DXVK"] = "1" if goton_cfg.get("use_dxvk", True) else "0"
    env["GOTON_USE_VKD3D"] = "1" if goton_cfg.get("use_vkd3d", True) else "0"
    env["GOTON_ESYNC"] = "1" if goton_cfg.get("esync", True) else "0"
    env["GOTON_FSYNC"] = "1" if goton_cfg.get("fsync", True) else "0"
    env["GOTON_MANGOHUD"] = "1" if goton_cfg.get("mangohud", False) else "0"
    env["GOTON_GAMESCOPE"] = "1" if goton_cfg.get("gamescope", False) else "0"
    prefix = (goton_cfg.get("prefix") or "").strip()
    if prefix:
        env["GOTON_PREFIX"] = prefix

    if not game_path:
        return None, env, "No game path configured."

    # Steam URL
    if game_path.startswith("steam://"):
        if is_windows():
            return ["cmd", "/c", "start", "", game_path], env, " ".join(["start", game_path])
        steam = (config.get("runner", {}).get("steam_path") or "").strip() or which("steam") or "steam"
        return [steam, game_path], env, f"{steam} {game_path}"

    p = Path(game_path)

    if runner == "custom":
        tmpl = (config.get("runner", {}).get("custom_command") or "").strip()
        if not tmpl:
            return None, env, "Custom command is empty."
        cmd_str = tmpl.replace("{game}", game_path).replace("{args}", args)
        return shlex.split(cmd_str, posix=not is_windows()), env, cmd_str

    if runner == "steam":
        steam = (config.get("runner", {}).get("steam_path") or "").strip() or which("steam")
        if steam:
            # If it's an exe, try steam://rungameid is not known; just run via steam protocol or open
            if is_windows():
                return ["cmd", "/c", "start", "", game_path], env, game_path
            return [steam, game_path] + arg_list, env, " ".join([steam, game_path] + arg_list)
        # fallback to direct
        runner = "auto"

    if runner == "wine":
        wine = (config.get("runner", {}).get("wine_path") or "").strip() or which("wine")
        if not wine:
            return None, env, "Wine not found."
        return [wine, game_path] + arg_list, env, " ".join([wine, game_path] + arg_list)

    if runner == "goton":
        goton = resolve_goton(config)
        if not goton:
            return None, env, "GoTon not found. Set GoTon path in Settings."
        cmd = [goton, "run", game_path] + arg_list
        return cmd, env, " ".join(cmd)

    # auto
    if is_windows():
        # On Windows, just launch the file directly (exe/lnk/url)
        if p.suffix.lower() in (".exe", ".bat", ".cmd", ".lnk", ".url"):
            return [game_path] + arg_list, env, " ".join([game_path] + arg_list)
        return ["cmd", "/c", "start", "", game_path], env, f"start {game_path}"
    else:
        # Linux: prefer goton for exe, else steam/wine/direct
        if p.suffix.lower() == ".exe":
            goton = resolve_goton(config)
            if goton:
                cmd = [goton, "run", game_path] + arg_list
                return cmd, env, " ".join(cmd)
            wine = (config.get("runner", {}).get("wine_path") or "").strip() or which("wine")
            if wine:
                return [wine, game_path] + arg_list, env, " ".join([wine, game_path] + arg_list)
            return None, env, "No GoTon/Wine found to run .exe"
        if os.access(game_path, os.X_OK):
            return [game_path] + arg_list, env, " ".join([game_path] + arg_list)
        return ["xdg-open", game_path], env, f"xdg-open {game_path}"


# --------------------------- GUI ---------------------------

def run_gui():
    try:
        import tkinter as tk
        from tkinter import ttk, filedialog, messagebox
    except Exception as e:
        print(f"Tkinter is not available: {e}")
        print("GoOS Portable requires Python with Tkinter for the GUI.")
        sys.exit(1)

    ensure_data()
    config = load_json(CONFIG_PATH, default_config())
    library = load_json(LIBRARY_PATH, {"games": []})

    def save_all():
        save_json(CONFIG_PATH, config)
        save_json(LIBRARY_PATH, library)

    root = tk.Tk()
    root.title(f"{APP_NAME} {VERSION} - {VENDOR}")
    root.geometry("980x640")
    root.minsize(860, 560)

    # Colors (GoOS theme)
    BG = "#0f1a16"
    BG2 = "#162622"
    BG3 = "#1d332c"
    FG = "#e7f5ee"
    ACCENT = "#00c878"
    MUTED = "#9bb5a8"

    root.configure(bg=BG)

    style = ttk.Style()
    try:
        style.theme_use("clam")
    except Exception:
        pass
    style.configure("TFrame", background=BG)
    style.configure("Sidebar.TFrame", background=BG2)
    style.configure("Card.TFrame", background=BG2)
    style.configure("TLabel", background=BG, foreground=FG, font=("Segoe UI", 10))
    style.configure("Muted.TLabel", background=BG, foreground=MUTED, font=("Segoe UI", 9))
    style.configure("Title.TLabel", background=BG, foreground=FG, font=("Segoe UI", 20, "bold"))
    style.configure("Accent.TLabel", background=BG, foreground=ACCENT, font=("Segoe UI", 10, "bold"))
    style.configure("Sidebar.TLabel", background=BG2, foreground=FG, font=("Segoe UI", 10))
    style.configure("Header.TLabel", background=BG2, foreground=FG, font=("Segoe UI", 14, "bold"))
    style.configure("TButton", font=("Segoe UI", 10), padding=6)
    style.configure("Accent.TButton", font=("Segoe UI", 10, "bold"), padding=6)
    style.map("Accent.TButton", background=[("active", "#00a864")])
    style.configure("TNotebook", background=BG, borderwidth=0)
    style.configure("TNotebook.Tab", padding=(12, 8), font=("Segoe UI", 10))
    style.configure("Treeview", background=BG2, fieldbackground=BG2, foreground=FG, rowheight=28, borderwidth=0)
    style.configure("Treeview.Heading", background=BG3, foreground=FG, font=("Segoe UI", 10, "bold"))
    style.map("Treeview", background=[("selected", "#245244")])

    # Layout
    root.columnconfigure(1, weight=1)
    root.rowconfigure(0, weight=1)

    sidebar = ttk.Frame(root, style="Sidebar.TFrame", padding=16)
    sidebar.grid(row=0, column=0, sticky="nsw")
    sidebar.grid_propagate(False)
    sidebar.configure(width=220)

    main = ttk.Frame(root, style="TFrame", padding=16)
    main.grid(row=0, column=1, sticky="nsew")
    main.columnconfigure(0, weight=1)
    main.rowconfigure(2, weight=1)

    # Sidebar content
    brand = tk.Label(sidebar, text="GoOS", bg=BG2, fg=ACCENT, font=("Segoe UI", 28, "bold"))
    brand.pack(anchor="w")
    tk.Label(sidebar, text="Portable", bg=BG2, fg=FG, font=("Segoe UI", 12)).pack(anchor="w")
    tk.Label(sidebar, text=f"by {VENDOR}", bg=BG2, fg=MUTED, font=("Segoe UI", 9)).pack(anchor="w", pady=(0, 20))

    status_var = tk.StringVar(value="Ready")
    info_lines = [
        f"Version: {VERSION}",
        f"GoTon: {config.get('goton',{}).get('version','1.0.5')}",
        f"Host: {platform.system()} {platform.release()}",
        f"USB: {ROOT.drive or ROOT.anchor}",
        "",
        "Mode: Portable (non-bootable)",
    ]
    for line in info_lines:
        tk.Label(sidebar, text=line, bg=BG2, fg=MUTED, font=("Segoe UI", 9), justify="left", wraplength=180).pack(anchor="w")

    tk.Label(sidebar, text="", bg=BG2).pack(expand=True, fill="both")

    def open_data_folder():
        DATA_DIR.mkdir(parents=True, exist_ok=True)
        open_path(str(DATA_DIR))

    def open_usb_folder():
        open_path(str(ROOT))

    ttk.Button(sidebar, text="Open USB Folder", command=open_usb_folder).pack(fill="x", pady=4)
    ttk.Button(sidebar, text="Open Data Folder", command=open_data_folder).pack(fill="x", pady=4)

    # Main header
    header = ttk.Frame(main, style="TFrame")
    header.grid(row=0, column=0, sticky="ew")
    header.columnconfigure(0, weight=1)
    ttk.Label(header, text="Game Library", style="Title.TLabel").grid(row=0, column=0, sticky="w")
    ttk.Label(header, text="Portable USB mode • No boot required • Your settings stay on this USB",
              style="Muted.TLabel").grid(row=1, column=0, sticky="w", pady=(2, 10))

    # Notebook
    notebook = ttk.Notebook(main)
    notebook.grid(row=2, column=0, sticky="nsew")

    tab_library = ttk.Frame(notebook, style="TFrame", padding=10)
    tab_settings = ttk.Frame(notebook, style="TFrame", padding=10)
    tab_about = ttk.Frame(notebook, style="TFrame", padding=10)
    notebook.add(tab_library, text="Library")
    notebook.add(tab_settings, text="GoTon / Settings")
    notebook.add(tab_about, text="About")

    # Library tab
    tab_library.columnconfigure(0, weight=1)
    tab_library.rowconfigure(0, weight=1)

    tree_frame = ttk.Frame(tab_library, style="TFrame")
    tree_frame.grid(row=0, column=0, sticky="nsew")
    tree_frame.columnconfigure(0, weight=1)
    tree_frame.rowconfigure(0, weight=1)

    columns = ("name", "runner", "path")
    tree = ttk.Treeview(tree_frame, columns=columns, show="headings", selectmode="browse")
    tree.heading("name", text="Name")
    tree.heading("runner", text="Runner")
    tree.heading("path", text="Path / Target")
    tree.column("name", width=220, anchor="w")
    tree.column("runner", width=100, anchor="w")
    tree.column("path", width=480, anchor="w")
    tree.grid(row=0, column=0, sticky="nsew")

    scroll = ttk.Scrollbar(tree_frame, orient="vertical", command=tree.yview)
    scroll.grid(row=0, column=1, sticky="ns")
    tree.configure(yscrollcommand=scroll.set)

    def refresh_library():
        for i in tree.get_children():
            tree.delete(i)
        for idx, g in enumerate(library.get("games", [])):
            tree.insert("", "end", iid=str(idx), values=(g.get("name",""), g.get("runner","auto"), g.get("path","")))

    def selected_index():
        sel = tree.selection()
        if not sel:
            return None
        try:
            return int(sel[0])
        except Exception:
            return None

    def add_game():
        path = filedialog.askopenfilename(title="Select game executable or shortcut",
                                          filetypes=[("Games/Executables", "*.exe *.lnk *.url *.bat *.cmd *.sh *.AppImage *.desktop *.*"), ("All files", "*.*")])
        if not path:
            return
        name = Path(path).stem
        # simple prompt via dialog
        name = prompt_text(root, "Add Game", "Game name:", name) or name
        runner = "auto"
        library.setdefault("games", []).append({"name": name, "path": path, "runner": runner, "args": ""})
        save_all()
        refresh_library()
        status_var.set(f"Added: {name}")
        log(f"Added game: {name} -> {path}")

    def remove_game():
        idx = selected_index()
        if idx is None:
            messagebox.showinfo(APP_NAME, "Select a game to remove.")
            return
        g = library["games"][idx]
        if not messagebox.askyesno(APP_NAME, f"Remove '{g.get('name','game')}' from library?"):
            return
        removed = library["games"].pop(idx)
        save_all()
        refresh_library()
        status_var.set(f"Removed: {removed.get('name','')}")
        log(f"Removed game: {removed.get('name','')}")

    def edit_game():
        idx = selected_index()
        if idx is None:
            messagebox.showinfo(APP_NAME, "Select a game to edit.")
            return
        g = library["games"][idx]
        edit_game_dialog(root, g, config, on_save=lambda: (save_all(), refresh_library()))

    def launch_selected():
        idx = selected_index()
        if idx is None:
            messagebox.showinfo(APP_NAME, "Select a game to launch.")
            return
        g = library["games"][idx]
        cmd, env, display = build_launch_command(g, config)
        if not cmd:
            messagebox.showerror(APP_NAME, f"Cannot launch game:\n{display}")
            return
        log(f"Launching: {g.get('name')} :: {display}")
        status_var.set(f"Launching: {g.get('name','')}")
        try:
            # On Windows, for direct exe with no shell we can just Popen
            subprocess.Popen(cmd, env=env, cwd=str(Path(g.get('path','.') or '.').parent) if g.get('path') else None)
        except Exception as e:
            log(f"Launch failed: {e}")
            messagebox.showerror(APP_NAME, f"Launch failed:\n{e}")

    btns = ttk.Frame(tab_library, style="TFrame")
    btns.grid(row=1, column=0, sticky="ew", pady=(10, 0))
    ttk.Button(btns, text="Add Game", command=add_game).pack(side="left", padx=(0, 6))
    ttk.Button(btns, text="Edit", command=edit_game).pack(side="left", padx=6)
    ttk.Button(btns, text="Remove", command=remove_game).pack(side="left", padx=6)
    ttk.Button(btns, text="Launch", style="Accent.TButton", command=launch_selected).pack(side="left", padx=6)
    ttk.Button(btns, text="Refresh", command=refresh_library).pack(side="left", padx=6)

    # Settings tab
    tab_settings.columnconfigure(1, weight=1)

    def setting_row(r, label, var, browse=None):
        ttk.Label(tab_settings, text=label).grid(row=r, column=0, sticky="w", pady=6, padx=(0, 10))
        ent = ttk.Entry(tab_settings, textvariable=var)
        ent.grid(row=r, column=1, sticky="ew", pady=6)
        if browse:
            ttk.Button(tab_settings, text="Browse", command=browse).grid(row=r, column=2, sticky="w", padx=(6,0))
        return ent

    goton_path_var = tk.StringVar(value=config.get("goton", {}).get("path", ""))
    prefix_var = tk.StringVar(value=config.get("goton", {}).get("prefix", ""))
    steam_var = tk.StringVar(value=config.get("runner", {}).get("steam_path", ""))
    wine_var = tk.StringVar(value=config.get("runner", {}).get("wine_path", ""))
    custom_var = tk.StringVar(value=config.get("runner", {}).get("custom_command", ""))

    def browse_goton():
        p = filedialog.askopenfilename(title="Select goton launcher")
        if p: goton_path_var.set(p)
    def browse_prefix():
        p = filedialog.askdirectory(title="Select GoTon/Wine prefix directory")
        if p: prefix_var.set(p)
    def browse_steam():
        p = filedialog.askopenfilename(title="Select Steam executable")
        if p: steam_var.set(p)
    def browse_wine():
        p = filedialog.askopenfilename(title="Select Wine executable")
        if p: wine_var.set(p)

    setting_row(0, "GoTon path:", goton_path_var, browse_goton)
    setting_row(1, "GoTon prefix:", prefix_var, browse_prefix)
    setting_row(2, "Steam path (optional):", steam_var, browse_steam)
    setting_row(3, "Wine path (optional):", wine_var, browse_wine)
    setting_row(4, "Custom command ({game} {args}):", custom_var)

    # toggles
    toggles = ttk.Frame(tab_settings, style="TFrame")
    toggles.grid(row=5, column=0, columnspan=3, sticky="w", pady=(12, 6))

    dxvk_var = tk.BooleanVar(value=bool(config.get("goton", {}).get("use_dxvk", True)))
    vkd3d_var = tk.BooleanVar(value=bool(config.get("goton", {}).get("use_vkd3d", True)))
    esync_var = tk.BooleanVar(value=bool(config.get("goton", {}).get("esync", True)))
    fsync_var = tk.BooleanVar(value=bool(config.get("goton", {}).get("fsync", True)))
    gamescope_var = tk.BooleanVar(value=bool(config.get("goton", {}).get("gamescope", False)))
    mangohud_var = tk.BooleanVar(value=bool(config.get("goton", {}).get("mangohud", False)))

    for i, (txt, var) in enumerate([
        ("DXVK (D3D9/10/11)", dxvk_var),
        ("VKD3D-Proton (D3D12)", vkd3d_var),
        ("Esync", esync_var),
        ("Fsync", fsync_var),
        ("Gamescope", gamescope_var),
        ("MangoHUD", mangohud_var),
    ]):
        ttk.Checkbutton(toggles, text=txt, variable=var).grid(row=i//2, column=i%2, sticky="w", padx=(0,20), pady=4)

    def save_settings():
        config.setdefault("goton", {})
        config.setdefault("runner", {})
        config["goton"]["path"] = goton_path_var.get().strip()
        config["goton"]["prefix"] = prefix_var.get().strip()
        config["goton"]["use_dxvk"] = bool(dxvk_var.get())
        config["goton"]["use_vkd3d"] = bool(vkd3d_var.get())
        config["goton"]["esync"] = bool(esync_var.get())
        config["goton"]["fsync"] = bool(fsync_var.get())
        config["goton"]["gamescope"] = bool(gamescope_var.get())
        config["goton"]["mangohud"] = bool(mangohud_var.get())
        config["runner"]["steam_path"] = steam_var.get().strip()
        config["runner"]["wine_path"] = wine_var.get().strip()
        config["runner"]["custom_command"] = custom_var.get().strip()
        save_all()
        status_var.set("Settings saved.")
        log("Settings saved")

    ttk.Button(tab_settings, text="Save Settings", style="Accent.TButton", command=save_settings).grid(row=6, column=0, sticky="w", pady=(16, 6))

    # About tab
    about_text = tk.Text(tab_about, wrap="word", bg=BG2, fg=FG, insertbackground=FG, relief="flat", padx=12, pady=12)
    about_text.pack(fill="both", expand=True)
    about_text.insert("1.0", f"""{APP_NAME} {VERSION}
by {VENDOR}

GoOS Portable is a NON-BOOTABLE portable software package for USB drives.
It runs on your existing Windows or Linux system and keeps your settings on the USB.

What it includes:
- GoOS-branded portable launcher
- Game library manager (stored on USB)
- GoTon 1.0.5 integration settings (DXVK/VKD3D/esync/fsync)
- Portable profiles/logs on the USB

GoTon 1.0.5 is GoSo Softwares' Proton-style compatibility layer (Wine + DXVK + VKD3D-Proton).

USB path: {ROOT}
Data path: {DATA_DIR}

Tip: Pair this with the full GoOS Linux build in the GoOS repo for the full gaming OS experience.
""")
    about_text.configure(state="disabled")

    # Status bar
    status_bar = tk.Label(main, textvariable=status_var, bg=BG, fg=MUTED, anchor="w", font=("Segoe UI", 9))
    status_bar.grid(row=3, column=0, sticky="ew", pady=(10, 0))

    refresh_library()
    log(f"{APP_NAME} started on {platform.platform()}")

    def on_close():
        save_all()
        root.destroy()

    root.protocol("WM_DELETE_WINDOW", on_close)
    root.mainloop()


def prompt_text(parent, title, label, initial=""):
    import tkinter as tk
    from tkinter import ttk

    win = tk.Toplevel(parent)
    win.title(title)
    win.transient(parent)
    win.grab_set()
    win.configure(bg="#162622")
    win.geometry("420x140")
    ttk.Label(win, text=label).pack(anchor="w", padx=12, pady=(12, 4))
    var = tk.StringVar(value=initial)
    ent = ttk.Entry(win, textvariable=var)
    ent.pack(fill="x", padx=12)
    ent.focus_set()
    ent.select_range(0, "end")

    result = {"value": None}

    def ok():
        result["value"] = var.get().strip()
        win.destroy()
    def cancel():
        win.destroy()

    btns = ttk.Frame(win)
    btns.pack(anchor="e", padx=12, pady=12)
    ttk.Button(btns, text="Cancel", command=cancel).pack(side="right", padx=4)
    ttk.Button(btns, text="OK", command=ok).pack(side="right", padx=4)
    win.bind("<Return>", lambda e: ok())
    win.bind("<Escape>", lambda e: cancel())
    parent.wait_window(win)
    return result["value"]


def edit_game_dialog(parent, game: dict, config: dict, on_save):
    import tkinter as tk
    from tkinter import ttk, filedialog

    win = tk.Toplevel(parent)
    win.title("Edit Game")
    win.transient(parent)
    win.grab_set()
    win.configure(bg="#162622")
    win.geometry("560x260")

    name_var = tk.StringVar(value=game.get("name", ""))
    path_var = tk.StringVar(value=game.get("path", ""))
    args_var = tk.StringVar(value=game.get("args", ""))
    runner_var = tk.StringVar(value=game.get("runner", "auto"))

    def row(r, label, var, browse=None):
        ttk.Label(win, text=label).grid(row=r, column=0, sticky="w", padx=12, pady=6)
        ttk.Entry(win, textvariable=var, width=50).grid(row=r, column=1, sticky="ew", padx=6, pady=6)
        if browse:
            ttk.Button(win, text="...", width=3, command=browse).grid(row=r, column=2, padx=(0,12))

    win.columnconfigure(1, weight=1)
    row(0, "Name:", name_var)
    row(1, "Path/Target:", path_var, lambda: path_var.set(filedialog.askopenfilename() or path_var.get()))
    row(2, "Arguments:", args_var)

    ttk.Label(win, text="Runner:").grid(row=3, column=0, sticky="w", padx=12, pady=6)
    runner_box = ttk.Combobox(win, textvariable=runner_var, values=["auto", "goton", "wine", "steam", "custom"], state="readonly", width=20)
    runner_box.grid(row=3, column=1, sticky="w", padx=6, pady=6)

    def save():
        game["name"] = name_var.get().strip() or game.get("name", "Game")
        game["path"] = path_var.get().strip()
        game["args"] = args_var.get().strip()
        game["runner"] = runner_var.get().strip() or "auto"
        on_save()
        win.destroy()

    btns = ttk.Frame(win)
    btns.grid(row=4, column=0, columnspan=3, sticky="e", padx=12, pady=16)
    ttk.Button(btns, text="Cancel", command=win.destroy).pack(side="right", padx=4)
    ttk.Button(btns, text="Save", style="Accent.TButton", command=save).pack(side="right", padx=4)


if __name__ == "__main__":
    run_gui()
