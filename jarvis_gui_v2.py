"""
JARVIS v2 - A bigger, more capable personal assistant for Windows.
Built for hands-free use - has a "Continuous Listening" mode so you don't
need to click anything after you turn it on.

============================================================
SETUP (run once in Command Prompt / PowerShell):
============================================================
    python -m pip install speechrecognition pyttsx3 psutil sounddevice numpy pillow

Optional, for smart AI answers to anything (not just fixed commands):
    python -m pip install anthropic
    Get a free API key at: https://console.anthropic.com/
    Paste the key into the "AI Key" box inside the app (top of window),
    then click "Save Key". This step is optional - everything else works
    without it.

RUN:
    python jarvis_gui_v2.py

============================================================
GMAIL ACCESS - IMPORTANT NOTE
============================================================
Full Gmail access (reading/sending real email) needs a separate setup
step with Google (called "OAuth"), which involves creating a small
project in Google Cloud Console and approving permissions. That's a
bigger task on its own - ask me (Claude) and we'll do it as a next step
together. For now, "open gmail" just opens Gmail in your browser, and
"check gmail" opens your inbox tab too.
"""

import os
import sys
import json
import hashlib
import subprocess
import webbrowser
import urllib.parse
import datetime
import threading
import queue

import tkinter as tk
from tkinter import scrolledtext, messagebox, simpledialog

try:
    import pyttsx3
    TTS_AVAILABLE = True
except ImportError:
    TTS_AVAILABLE = False

try:
    import speech_recognition as sr
    import sounddevice as sd
    import numpy  # required by sounddevice
    VOICE_AVAILABLE = True
except ImportError:
    VOICE_AVAILABLE = False

try:
    import psutil
    PSUTIL_AVAILABLE = True
except ImportError:
    PSUTIL_AVAILABLE = False

try:
    from PIL import ImageGrab
    SCREENSHOT_AVAILABLE = True
except ImportError:
    SCREENSHOT_AVAILABLE = False

try:
    import anthropic
    ANTHROPIC_AVAILABLE = True
except ImportError:
    ANTHROPIC_AVAILABLE = False


CONFIG_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "jarvis_config.json")


def load_config():
    if os.path.exists(CONFIG_PATH):
        try:
            with open(CONFIG_PATH, "r") as f:
                return json.load(f)
        except Exception:
            return {}
    return {}


def save_config(cfg):
    try:
        with open(CONFIG_PATH, "w") as f:
            json.dump(cfg, f)
    except Exception:
        pass


def hash_code(code: str) -> str:
    return hashlib.sha256(code.encode("utf-8")).hexdigest()


def check_passcode(root, cfg) -> bool:
    """Blocks until the correct passcode is entered. Returns True if allowed to proceed."""
    stored_hash = cfg.get("passcode_hash")

    if not stored_hash:
        # First time - set up a new passcode
        while True:
            code = simpledialog.askstring(
                "Set up Jarvis passcode",
                "No passcode set yet. Create one now (only you should know it):",
                show="*", parent=root
            )
            if code is None:
                return False  # user cancelled
            if len(code.strip()) < 3:
                messagebox.showwarning("Too short", "Please use at least 3 characters.")
                continue
            confirm = simpledialog.askstring(
                "Confirm passcode", "Type it again to confirm:", show="*", parent=root
            )
            if code == confirm:
                cfg["passcode_hash"] = hash_code(code.strip())
                save_config(cfg)
                messagebox.showinfo("All set", "Passcode saved. Jarvis will ask for it every time it starts.")
                return True
            else:
                messagebox.showwarning("No match", "Passcodes didn't match. Try again.")

    # Passcode already exists - ask for it
    attempts = 0
    while attempts < 5:
        code = simpledialog.askstring(
            "JARVIS locked", "Enter your passcode to start Jarvis:", show="*", parent=root
        )
        if code is None:
            return False  # user cancelled
        if hash_code(code.strip()) == stored_hash:
            return True
        attempts += 1
        messagebox.showwarning("Incorrect", f"Wrong passcode. Attempt {attempts}/5.")

    messagebox.showerror("Locked out", "Too many wrong attempts. Jarvis will now close.")
    return False


# ---------------------------------------------------------------------------
# TEXT-TO-SPEECH (own thread so it never freezes the window)
# ---------------------------------------------------------------------------
tts_queue = queue.Queue()
speaking_event = threading.Event()


def tts_worker():
    if not TTS_AVAILABLE:
        return
    try:
        engine = pyttsx3.init()
        engine.setProperty("rate", 175)
    except Exception:
        return
    while True:
        text = tts_queue.get()
        if text is None:
            break
        speaking_event.set()
        try:
            engine.say(text)
            engine.runAndWait()
        except Exception:
            pass
        finally:
            speaking_event.clear()


threading.Thread(target=tts_worker, daemon=True).start()


# ---------------------------------------------------------------------------
# APP PATHS / WEBSITES - edit these to match your PC
# ---------------------------------------------------------------------------
APPS = {
    "notepad": "notepad.exe",
    "calculator": "calc.exe",
    "paint": "mspaint.exe",
    "chrome": r"C:\Program Files\Google\Chrome\Application\chrome.exe",
    "vscode": r"C:\Users\%USERNAME%\AppData\Local\Programs\Microsoft VS Code\Code.exe",
    "file explorer": "explorer.exe",
    "task manager": "taskmgr.exe",
    "cmd": "cmd.exe",
}

WEBSITES = {
    "youtube": "https://youtube.com",
    "google": "https://google.com",
    "gmail": "https://mail.google.com",
    "whatsapp": "https://web.whatsapp.com",
}

FOLDERS = {
    "documents": os.path.join(os.path.expanduser("~"), "Documents"),
    "downloads": os.path.join(os.path.expanduser("~"), "Downloads"),
    "desktop": os.path.join(os.path.expanduser("~"), "Desktop"),
    "pictures": os.path.join(os.path.expanduser("~"), "Pictures"),
}

SAMPLE_RATE = 16000
RECORD_SECONDS = 5

# --- Retro terminal color palette ---------------------------------------
BG = "#000000"
FG = "#39ff14"        # bright terminal green
FG_DIM = "#0e7a12"    # dim green
FG_MID = "#1fbf2f"
AMBER = "#ffb000"     # used for "listening" state
FONT_MAIN = ("Consolas", 12)
FONT_TITLE = ("Consolas", 30, "bold")


def play_boot_sound():
    try:
        import winsound
        winsound.Beep(500, 90)
        winsound.Beep(750, 90)
        winsound.Beep(1100, 140)
    except Exception:
        pass


def show_boot_splash(root, on_complete):
    """Retro typewriter title screen with a boot beep, then hands off to on_complete()."""
    splash = tk.Toplevel(root)
    splash.overrideredirect(True)
    splash.configure(bg=BG)
    w, h = 640, 260
    ws, hs = splash.winfo_screenwidth(), splash.winfo_screenheight()
    splash.geometry(f"{w}x{h}+{(ws - w) // 2}+{(hs - h) // 2}")
    try:
        splash.attributes("-topmost", True)
    except Exception:
        pass

    label = tk.Label(splash, text="", font=FONT_TITLE, fg=FG, bg=BG)
    label.pack(expand=True)
    sub = tk.Label(splash, text="", font=("Consolas", 11), fg=FG_DIM, bg=BG)
    sub.pack(pady=(0, 20))

    play_boot_sound()
    full_text = "J.A.R.V.I.S."
    boot_lines = ["INITIALIZING CORE...", "SYSTEMS ONLINE."]

    def type_letter(i=0):
        if i <= len(full_text):
            label.config(text=full_text[:i])
            splash.after(75, type_letter, i + 1)
        else:
            splash.after(200, type_sub, 0)

    def type_sub(line_i):
        if line_i < len(boot_lines):
            sub.config(text=boot_lines[line_i])
            splash.after(450, type_sub, line_i + 1)
        else:
            splash.after(400, fade_out, 1.0)

    def fade_out(alpha):
        if alpha <= 0:
            splash.destroy()
            on_complete()
            return
        try:
            splash.attributes("-alpha", alpha)
        except Exception:
            splash.destroy()
            on_complete()
            return
        splash.after(25, fade_out, alpha - 0.07)

    type_letter()


def find_installed_app(name: str):
    """Searches Start Menu shortcuts for an app/game matching the spoken name.
    Returns a path to launch, or None if nothing close enough was found."""
    import difflib

    search_dirs = [
        os.path.join(os.environ.get("ProgramData", r"C:\ProgramData"),
                     "Microsoft", "Windows", "Start Menu", "Programs"),
        os.path.join(os.environ.get("APPDATA", ""),
                     "Microsoft", "Windows", "Start Menu", "Programs"),
    ]

    candidates = []  # (display_name, full_path)
    for base in search_dirs:
        if not os.path.isdir(base):
            continue
        for root_dir, _, files in os.walk(base):
            for f in files:
                if f.lower().endswith((".lnk", ".exe")):
                    display = os.path.splitext(f)[0]
                    candidates.append((display, os.path.join(root_dir, f)))

    if not candidates:
        return None

    names = [c[0] for c in candidates]
    lname = name.lower()

    # exact / substring match first
    for disp, path in candidates:
        if lname == disp.lower() or lname in disp.lower():
            return path

    # fuzzy match as a fallback
    matches = difflib.get_close_matches(name, names, n=1, cutoff=0.55)
    if matches:
        for disp, path in candidates:
            if disp == matches[0]:
                return path

    return None


# ---------------------------------------------------------------------------
# GUI APPLICATION
# ---------------------------------------------------------------------------
class JarvisGUI:
    def __init__(self, root):
        self.root = root
        self.cfg = load_config()
        self.api_key = self.cfg.get("api_key", "")
        self.pending_action = None
        self.continuous_mode = tk.BooleanVar(value=False)

        root.title("J.A.R.V.I.S.")
        root.geometry("760x680")
        root.minsize(560, 480)
        root.configure(bg=BG)

        # --- Top bar: title + status ----------------------------------
        top_frame = tk.Frame(root, bg=BG)
        top_frame.pack(fill="x", padx=16, pady=(12, 2))

        title = tk.Label(
            top_frame, text="J . A . R . V . I . S .", fg=FG, bg=BG, font=FONT_TITLE
        )
        title.pack(side="left")

        self.status_label = tk.Label(
            top_frame, text="● READY", fg=FG, bg=BG, font=("Consolas", 10, "bold")
        )
        self.status_label.pack(side="right", padx=6)

        tk.Frame(root, bg=FG_DIM, height=1).pack(fill="x", padx=16, pady=(4, 0))

        # --- Settings row (collapsed-feel, small) -----------------------
        key_frame = tk.Frame(root, bg=BG)
        key_frame.pack(fill="x", padx=16, pady=(6, 2))

        tk.Label(
            key_frame, text="AI KEY:", fg=FG_DIM, bg=BG, font=("Consolas", 8)
        ).pack(side="left")

        self.key_entry = tk.Entry(
            key_frame, bg="#001a00", fg=FG, font=("Consolas", 8),
            insertbackground=FG, relief="flat", show="*"
        )
        self.key_entry.pack(side="left", expand=True, fill="x", padx=6, ipady=2)
        if self.cfg.get("api_key"):
            self.key_entry.insert(0, self.cfg["api_key"])

        tk.Button(
            key_frame, text="SAVE", command=self.save_key,
            bg=BG, fg=FG_DIM, relief="solid", bd=1, padx=8, font=("Consolas", 8),
            activebackground="#001a00", activeforeground=FG
        ).pack(side="left", padx=(0, 4))

        tk.Button(
            key_frame, text="PASSCODE", command=self.change_passcode,
            bg=BG, fg=FG_DIM, relief="solid", bd=1, padx=8, font=("Consolas", 8),
            activebackground="#001a00", activeforeground=FG
        ).pack(side="left")

        # --- Animated voice orb (hero element, takes most of the space) --
        self.orb_canvas = tk.Canvas(root, bg=BG, highlightthickness=0)
        self.orb_canvas.pack(expand=True, fill="both", padx=16, pady=(6, 2))
        self.anim_phase = 0.0
        self.is_listening = False
        self.animate_orb()

        # --- Compact chat log, sits right above the input bar -----------
        self.log = scrolledtext.ScrolledText(
            root, wrap=tk.WORD, bg="#000d00", fg=FG,
            font=("Consolas", 10), insertbackground=FG, state="disabled",
            height=7, relief="solid", bd=1, highlightthickness=0
        )
        self.log.pack(fill="x", padx=16, pady=(2, 6))

        # --- Controls row -------------------------------------------------
        controls = tk.Frame(root, bg=BG)
        controls.pack(fill="x", padx=16, pady=(0, 4))

        self.continuous_check = tk.Checkbutton(
            controls, text="HANDS-FREE MODE",
            variable=self.continuous_mode, command=self.toggle_continuous,
            fg=FG_DIM, bg=BG, selectcolor="#001a00",
            activebackground=BG, activeforeground=FG,
            font=("Consolas", 9)
        )
        self.continuous_check.pack(side="left")

        # --- Input row -------------------------------------------------
        input_frame = tk.Frame(root, bg=BG)
        input_frame.pack(fill="x", padx=16, pady=(0, 14))

        self.entry = tk.Entry(
            input_frame, bg="#001a00", fg=FG, font=("Consolas", 12),
            insertbackground=FG, relief="solid", bd=1
        )
        self.entry.pack(side="left", expand=True, fill="x", ipady=7, padx=(0, 8))
        self.entry.bind("<Return>", lambda _e: self.submit_text())
        self.entry.focus()

        tk.Button(
            input_frame, text="SEND", command=self.submit_text,
            bg=BG, fg=FG, relief="solid", bd=1, padx=14, font=("Consolas", 10, "bold"),
            activebackground="#001a00", activeforeground=FG
        ).pack(side="left", padx=(0, 8))

        mic_state = "normal" if VOICE_AVAILABLE else "disabled"
        self.mic_btn = tk.Button(
            input_frame, text="🎤 SPEAK", command=self.start_listen,
            bg=BG, fg=AMBER, relief="solid", bd=1, padx=14, font=("Consolas", 10, "bold"),
            activebackground="#1a1100", activeforeground=AMBER, state=mic_state
        )
        self.mic_btn.pack(side="left")

        self.append_log("JARVIS", "All systems online. Type a command, press Speak, "
                                   "or turn on Hands-free mode.")
        tts_queue.put("Hello, I am Jarvis. How can I help you today?")

        if not VOICE_AVAILABLE:
            self.append_log(
                "JARVIS",
                "(Voice packages not installed - mic disabled. Run: "
                "python -m pip install speechrecognition sounddevice numpy)"
            )

    # -- setup helpers ---------------------------------------------------
    def change_passcode(self):
        old = simpledialog.askstring("Verify", "Enter your current passcode:", show="*", parent=self.root)
        if old is None:
            return
        if hash_code(old.strip()) != self.cfg.get("passcode_hash"):
            messagebox.showwarning("Incorrect", "That's not the current passcode.")
            return
        new = simpledialog.askstring("New passcode", "Enter a new passcode:", show="*", parent=self.root)
        if not new or len(new.strip()) < 3:
            messagebox.showwarning("Too short", "Please use at least 3 characters.")
            return
        confirm = simpledialog.askstring("Confirm", "Type the new passcode again:", show="*", parent=self.root)
        if new != confirm:
            messagebox.showwarning("No match", "Passcodes didn't match.")
            return
        self.cfg["passcode_hash"] = hash_code(new.strip())
        save_config(self.cfg)
        messagebox.showinfo("Done", "Passcode updated.")

    def save_key(self):
        key = self.key_entry.get().strip()
        self.api_key = key
        self.cfg["api_key"] = key
        save_config(self.cfg)
        if not ANTHROPIC_AVAILABLE:
            messagebox.showinfo(
                "Almost done",
                "Key saved. Now run this once in your terminal, then restart Jarvis:\n\n"
                "python -m pip install anthropic"
            )
        else:
            self.append_log("JARVIS", "AI key saved. I can now answer general questions too.")

    def set_status(self, text, color):
        self.status_label.configure(text=text, fg=color)

    # -- animated voice orb --------------------------------------------------
    def animate_orb(self):
        import math

        c = self.orb_canvas
        c.delete("all")
        w = max(c.winfo_width(), 200)
        h = max(c.winfo_height(), 150)
        cx, cy = w // 2, h // 2

        if speaking_event.is_set():
            core, rings, amp, speed, n_rings = FG, ["#0e7a12", "#1fbf2f", "#39ff14", "#a6ffb0"], 14, 0.22, 4
        elif self.is_listening:
            core, rings, amp, speed, n_rings = AMBER, ["#7a4d00", "#b37a00", "#ffb000", "#ffd680"], 16, 0.3, 4
        else:
            core, rings, amp, speed, n_rings = FG_DIM, ["#052905", "#0e7a12"], 4, 0.05, 2

        self.anim_phase += speed
        base_r = min(w, h) * 0.11

        for i in range(n_rings):
            radius = base_r + i * (base_r * 0.7) + amp * math.sin(self.anim_phase - i * 0.7)
            width = max(1, 3 - i)
            c.create_oval(
                cx - radius, cy - radius, cx + radius, cy + radius,
                outline=rings[i % len(rings)], width=width
            )

        core_radius = base_r * 0.7 + (amp * 0.3) * math.sin(self.anim_phase * 1.4)
        c.create_oval(
            cx - core_radius, cy - core_radius, cx + core_radius, cy + core_radius,
            fill=core, outline=""
        )
        # small crosshair ticks for a "HUD" feel
        for angle_deg in range(0, 360, 45):
            a = math.radians(angle_deg + self.anim_phase * 8)
            r1, r2 = base_r * 2.6, base_r * 2.8
            x1, y1 = cx + r1 * math.cos(a), cy + r1 * math.sin(a)
            x2, y2 = cx + r2 * math.cos(a), cy + r2 * math.sin(a)
            c.create_line(x1, y1, x2, y2, fill=FG_DIM, width=1)

        self.root.after(30, self.animate_orb)

    # -- logging / speaking -----------------------------------------------
    def append_log(self, who, text):
        if threading.current_thread() is not threading.main_thread():
            try:
                self.root.after(0, self.append_log, who, text)
            except tk.TclError:
                pass
            return
        try:
            if not self.root.winfo_exists():
                return
            self.log.configure(state="normal")
            self.log.insert(tk.END, f"{who}: {text}\n\n")
            self.log.see(tk.END)
            self.log.configure(state="disabled")
        except tk.TclError:
            pass

    def say_and_log(self, text):
        self.append_log("JARVIS", text)
        if TTS_AVAILABLE:
            tts_queue.put(text)

    # -- text input --------------------------------------------------------
    def submit_text(self):
        command = self.entry.get().strip()
        if not command:
            return
        self.entry.delete(0, tk.END)
        self.append_log("You", command)
        threading.Thread(target=self._process_and_continue, args=(command,), daemon=True).start()

    # -- hands-free / continuous mode --------------------------------------
    def toggle_continuous(self):
        if self.continuous_mode.get():
            if not VOICE_AVAILABLE:
                messagebox.showwarning("Voice not available", "Install voice packages first.")
                self.continuous_mode.set(False)
                return
            self.say_and_log("Hands-free mode on. I'll keep listening after each reply.")
            self.mic_btn.configure(state="disabled")
            self._schedule_next_listen()
        else:
            self.say_and_log("Hands-free mode off.")
            if not self.is_listening:
                self.mic_btn.configure(state="normal", text="🎤 SPEAK")

    # -- voice input --------------------------------------------------------
    def start_listen(self, auto=False):
        if self.is_listening or not VOICE_AVAILABLE:
            return
        if not auto:
            self.mic_btn.configure(state="disabled", text="Listening...")
        self.set_status("● LISTENING", AMBER)
        self.is_listening = True
        threading.Thread(target=self._listen_thread, args=(auto,), daemon=True).start()

    def _listen_thread(self, auto):
        text = self.listen_voice()
        try:
            self.root.after(0, self._on_voice_result, text, auto)
        except tk.TclError:
            pass

    def _on_voice_result(self, text, auto):
        self.is_listening = False
        if not self.continuous_mode.get():
            self.mic_btn.configure(state="normal", text="🎤 SPEAK")
        self.set_status("● READY", FG)
        if text:
            self.append_log("You", text)
            threading.Thread(target=self._process_and_continue, args=(text,), daemon=True).start()
        elif self.continuous_mode.get():
            # nothing heard, just keep listening
            self._schedule_next_listen()

    def _schedule_next_listen(self):
        try:
            if not self.continuous_mode.get() or not self.root.winfo_exists():
                return
        except tk.TclError:
            return
        if speaking_event.is_set() or not tts_queue.empty():
            self.root.after(150, self._schedule_next_listen)
            return
        self.start_listen(auto=True)

    def _process_and_continue(self, command):
        self.handle_command(command)
        try:
            self.root.after(0, self._schedule_next_listen)
        except tk.TclError:
            pass

    def listen_voice(self) -> str:
        recognizer = sr.Recognizer()
        try:
            recording = sd.rec(
                int(RECORD_SECONDS * SAMPLE_RATE),
                samplerate=SAMPLE_RATE, channels=1, dtype="int16"
            )
            sd.wait()
            audio_data = sr.AudioData(recording.tobytes(), SAMPLE_RATE, 2)
            return recognizer.recognize_google(audio_data)
        except sr.UnknownValueError:
            return ""
        except Exception as e:
            self.say_and_log(f"Microphone error: {e}")
            return ""

    # -- AI fallback (optional) ---------------------------------------------
    def ask_ai(self, question: str) -> str:
        key = self.api_key
        if not key or not ANTHROPIC_AVAILABLE:
            return ("I didn't understand that as a command. Try 'open notepad', "
                    "'search for cats', or 'what's the time'. "
                    "(Add an AI key at the top of the window so I can answer "
                    "anything, not just fixed commands.)")
        try:
            client = anthropic.Anthropic(api_key=key)
            response = client.messages.create(
                model="claude-sonnet-4-5",
                max_tokens=300,
                messages=[{"role": "user", "content": question}],
            )
            return response.content[0].text
        except Exception as e:
            return f"I couldn't reach the AI service. Error: {e}"

    # -- command handling -----------------------------------------------------
    def _run_hidden(self, args):
        subprocess.run(args, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))

    def handle_command(self, command: str):
        command = command.lower().strip()
        if not command:
            return

        # confirmations for risky actions take priority
        if command in ("confirm shutdown", "yes shutdown") and self.pending_action == "shutdown":
            self.say_and_log("Shutting down the PC now.")
            self._run_hidden(["shutdown", "/s", "/t", "5"])
            self.pending_action = None
            return
        if command in ("confirm restart", "yes restart") and self.pending_action == "restart":
            self.say_and_log("Restarting the PC now.")
            self._run_hidden(["shutdown", "/r", "/t", "5"])
            self.pending_action = None
            return

        if any(g in command for g in ["how are you", "how're you"]):
            self.say_and_log("I'm running smoothly, thanks for asking! What can I do for you?")
            return

        if "who are you" in command or "what are you" in command:
            self.say_and_log("I'm Jarvis, your personal desktop assistant.")
            return

        if command in ("hello", "hi", "hey") or command.strip() == "help" or "what can you do" in command:
            self.say_and_log(
                "You can say things like: open notepad, open chrome, open youtube, "
                "search for something, what's the time, take a screenshot, "
                "open downloads folder, volume up, lock my pc, battery status, or exit. "
                "You can also just ask me a question."
            )
            return

        if "thank" in command:
            self.say_and_log("You're welcome!")
            return

        if "time" in command:
            now = datetime.datetime.now().strftime("%I:%M %p")
            self.say_and_log(f"It's currently {now}")
            return

        if "date" in command:
            today = datetime.datetime.now().strftime("%A, %B %d, %Y")
            self.say_and_log(f"Today is {today}")
            return

        # open apps / websites / folders
        if command.startswith("open "):
            target = command[len("open "):].strip()
            if target in WEBSITES:
                self.say_and_log(f"Opening {target}")
                webbrowser.open(WEBSITES[target])
                return
            folder_key = target[:-len(" folder")].strip() if target.endswith(" folder") else target
            if folder_key in FOLDERS:
                self.say_and_log(f"Opening your {folder_key} folder")
                os.startfile(FOLDERS[folder_key])
                return
            if target in APPS:
                self.say_and_log(f"Opening {target}")
                try:
                    subprocess.Popen(os.path.expandvars(APPS[target]))
                except Exception as e:
                    self.say_and_log(f"I couldn't open {target}. Error: {e}")
                return

            # not in our fixed lists - search installed programs/games instead
            found_path = find_installed_app(target)
            if found_path:
                self.say_and_log(f"Found it - opening {target}")
                try:
                    os.startfile(found_path)
                except Exception as e:
                    self.say_and_log(f"I found {target} but couldn't launch it. Error: {e}")
            else:
                self.say_and_log(f"I couldn't find anything installed called {target}.")
            return

        if "check gmail" in command or "check email" in command:
            self.say_and_log("Opening your Gmail inbox.")
            webbrowser.open("https://mail.google.com/mail/u/0/#inbox")
            return

        # close apps
        if command.startswith("close "):
            target = command[len("close "):].strip()
            exe_map = {
                "notepad": "notepad.exe",
                "calculator": "CalculatorApp.exe",
                "chrome": "chrome.exe",
                "vscode": "Code.exe",
                "cmd": "cmd.exe",
            }
            exe = exe_map.get(target)
            if exe:
                self._run_hidden(["taskkill", "/f", "/im", exe])
                self.say_and_log(f"Closing {target}")
            else:
                self.say_and_log(f"I don't know the process name for {target}.")
            return

        # web search
        if command.startswith("search for ") or command.startswith("search "):
            prefix = "search for " if command.startswith("search for ") else "search "
            query = command[len(prefix):].strip()
            self.say_and_log(f"Searching for {query}")
            webbrowser.open(f"https://www.google.com/search?q={urllib.parse.quote_plus(query)}")
            return

        # volume control (uses Windows media keys, no extra install needed)
        if "volume up" in command or "increase volume" in command:
            self._send_media_key(175)
            self.say_and_log("Turning the volume up")
            return
        if "volume down" in command or "decrease volume" in command:
            self._send_media_key(174)
            self.say_and_log("Turning the volume down")
            return
        if "mute" in command:
            self._send_media_key(173)
            self.say_and_log("Toggling mute")
            return
        if "play" in command or "pause" in command:
            self._send_media_key(179)
            self.say_and_log("Toggling play/pause")
            return

        # screenshot
        if "screenshot" in command:
            if SCREENSHOT_AVAILABLE:
                path = os.path.join(
                    os.path.expanduser("~"), "Desktop",
                    f"screenshot_{datetime.datetime.now().strftime('%Y%m%d_%H%M%S')}.png"
                )
                ImageGrab.grab().save(path)
                self.say_and_log(f"Screenshot saved to your Desktop as {os.path.basename(path)}")
            else:
                self.say_and_log("Screenshot needs the pillow package. Run: python -m pip install pillow")
            return

        # battery
        if "battery" in command:
            if PSUTIL_AVAILABLE:
                batt = psutil.sensors_battery()
                if batt:
                    plugged = "and it's charging" if batt.power_plugged else "and it's not charging"
                    self.say_and_log(f"Battery is at {batt.percent} percent, {plugged}.")
                else:
                    self.say_and_log("I couldn't detect a battery - this might be a desktop PC.")
            else:
                self.say_and_log("Battery status needs psutil. Run: python -m pip install psutil")
            return

        # empty recycle bin
        if "empty" in command and ("recycle" in command or "bin" in command or "trash" in command):
            try:
                import ctypes
                ctypes.windll.shell32.SHEmptyRecycleBinW(None, None, 0x00000001 | 0x00000002 | 0x00000004)
                self.say_and_log("Recycle bin emptied.")
            except Exception as e:
                self.say_and_log(f"I couldn't empty the recycle bin. Error: {e}")
            return

        # lock / sleep / shutdown / restart
        if "lock" in command and "pc" in command:
            self.say_and_log("Locking your PC")
            self._run_hidden(["rundll32.exe", "user32.dll,LockWorkStation"])
            return

        if "sleep" in command and ("pc" in command or "computer" in command):
            self.say_and_log("Putting the PC to sleep")
            self._run_hidden(["rundll32.exe", "powrprof.dll,SetSuspendState", "0,1,0"])
            return

        if "shutdown pc" in command or "shut down pc" in command or "shutdown computer" in command:
            self.say_and_log("Say 'confirm shutdown' to proceed, or ignore to cancel.")
            self.pending_action = "shutdown"
            return

        if "restart pc" in command or "restart computer" in command:
            self.say_and_log("Say 'confirm restart' to proceed, or ignore to cancel.")
            self.pending_action = "restart"
            return

        if any(word in command for word in ["exit", "quit", "close jarvis"]):
            self.say_and_log("Goodbye!")
            try:
                self.root.after(0, lambda: self.root.after(500, self.root.destroy))
            except tk.TclError:
                pass
            return

        # fallback: ask the AI if a key is configured, otherwise give a hint
        response = self.ask_ai(command)
        self.say_and_log(response)

    def _send_media_key(self, keycode):
        import ctypes
        KEYEVENTF_KEYUP = 0x0002
        ctypes.windll.user32.keybd_event(keycode, 0, 0, 0)
        ctypes.windll.user32.keybd_event(keycode, 0, KEYEVENTF_KEYUP, 0)


if __name__ == "__main__":
    root = tk.Tk()
    root.withdraw()  # hide main window until passcode is verified

    cfg = load_config()
    if not check_passcode(root, cfg):
        root.destroy()
        sys.exit()

    def launch_main():
        root.deiconify()
        JarvisGUI(root)

    show_boot_splash(root, launch_main)
    root.mainloop()
