"""
JARVIS (GUI version) - A simple personal assistant for Windows
Runs in its own window. No terminal / VS Code needed after setup.

SETUP (run once in Command Prompt / PowerShell):
    python -m pip install speechrecognition pyttsx3 psutil sounddevice numpy

RUN MANUALLY:
    python jarvis_gui.py

TO AUTO-START ON BOOT (no console window, no VS Code):
    See the instructions at the bottom of this file / in the chat message.
"""

import os
import subprocess
import webbrowser
import datetime
import threading
import queue

import tkinter as tk
from tkinter import scrolledtext

import pyttsx3

try:
    import speech_recognition as sr
    import sounddevice as sd
    import numpy as np
    VOICE_AVAILABLE = True
except ImportError:
    VOICE_AVAILABLE = False

# ---------------------------------------------------------------------------
# TEXT-TO-SPEECH SETUP (runs on its own thread so it never freezes the GUI)
# ---------------------------------------------------------------------------
tts_queue = queue.Queue()


def tts_worker():
    engine = pyttsx3.init()
    engine.setProperty("rate", 175)
    while True:
        text = tts_queue.get()
        if text is None:
            break
        engine.say(text)
        engine.runAndWait()


threading.Thread(target=tts_worker, daemon=True).start()


# ---------------------------------------------------------------------------
# APP PATHS - EDIT THIS to match programs installed on YOUR pc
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

SAMPLE_RATE = 16000
RECORD_SECONDS = 5


# ---------------------------------------------------------------------------
# GUI APPLICATION
# ---------------------------------------------------------------------------
class JarvisGUI:
    def __init__(self, root):
        self.root = root
        root.title("JARVIS")
        root.geometry("520x600")
        root.configure(bg="#0d1117")

        title = tk.Label(
            root, text="J.A.R.V.I.S.", fg="#58a6ff", bg="#0d1117",
            font=("Consolas", 22, "bold")
        )
        title.pack(pady=(15, 5))

        self.log = scrolledtext.ScrolledText(
            root, wrap=tk.WORD, bg="#010409", fg="#c9d1d9",
            font=("Consolas", 11), insertbackground="white", state="disabled"
        )
        self.log.pack(expand=True, fill="both", padx=12, pady=10)

        input_frame = tk.Frame(root, bg="#0d1117")
        input_frame.pack(fill="x", padx=12, pady=(0, 12))

        self.entry = tk.Entry(
            input_frame, bg="#161b22", fg="white", font=("Consolas", 12),
            insertbackground="white", relief="flat"
        )
        self.entry.pack(side="left", expand=True, fill="x", ipady=6, padx=(0, 8))
        self.entry.bind("<Return>", lambda e: self.submit_text())
        self.entry.focus()

        send_btn = tk.Button(
            input_frame, text="Send", command=self.submit_text,
            bg="#238636", fg="white", relief="flat", padx=14
        )
        send_btn.pack(side="left", padx=(0, 8))

        mic_state = "normal" if VOICE_AVAILABLE else "disabled"
        self.mic_btn = tk.Button(
            input_frame, text="🎤 Speak", command=self.start_listen,
            bg="#1f6feb", fg="white", relief="flat", padx=14, state=mic_state
        )
        self.mic_btn.pack(side="left")

        self.append_log("JARVIS", "Hello, I am Jarvis. Type a command or press Speak.")
        self.speak("Hello, I am Jarvis. How can I help you today?")

        if not VOICE_AVAILABLE:
            self.append_log(
                "JARVIS",
                "(Voice packages not installed - mic button disabled. "
                "Run: python -m pip install speechrecognition sounddevice numpy)"
            )

    # -- logging / speaking -------------------------------------------------
    def append_log(self, who, text):
        self.log.configure(state="normal")
        self.log.insert(tk.END, f"{who}: {text}\n")
        self.log.see(tk.END)
        self.log.configure(state="disabled")

    def speak(self, text):
        self.append_log("JARVIS", text) if False else None  # already logged by caller when needed
        tts_queue.put(text)

    def say_and_log(self, text):
        self.append_log("JARVIS", text)
        tts_queue.put(text)

    # -- text input -----------------------------------------------------
    def submit_text(self):
        command = self.entry.get().strip()
        if not command:
            return
        self.entry.delete(0, tk.END)
        self.append_log("You", command)
        threading.Thread(target=self.handle_command, args=(command,), daemon=True).start()

    # -- voice input ------------------------------------------------------
    def start_listen(self):
        self.mic_btn.configure(state="disabled", text="Listening...")
        threading.Thread(target=self._listen_thread, daemon=True).start()

    def _listen_thread(self):
        text = self.listen_voice()
        self.root.after(0, self._on_voice_result, text)

    def _on_voice_result(self, text):
        self.mic_btn.configure(state="normal", text="🎤 Speak")
        if text:
            self.append_log("You", text)
            self.handle_command(text)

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
            self.root.after(0, self.say_and_log, "Sorry, I didn't catch that.")
            return ""
        except Exception as e:
            self.root.after(0, self.say_and_log, f"Microphone error: {e}")
            return ""

    # -- command handling -----------------------------------------------
    def handle_command(self, command: str):
        command = command.lower().strip()
        if not command:
            return

        if command in ("hello", "hi", "hey") or "help" in command:
            self.say_and_log(
                "You can say: open notepad, open chrome, open youtube, "
                "search for something, what's the time, what's the date, "
                "lock my pc, or exit."
            )
            return

        if "time" in command:
            now = datetime.datetime.now().strftime("%I:%M %p")
            self.say_and_log(f"It's currently {now}")
            return

        if "date" in command:
            today = datetime.datetime.now().strftime("%A, %B %d, %Y")
            self.say_and_log(f"Today is {today}")
            return

        if command.startswith("open "):
            target = command.replace("open ", "").strip()
            if target in WEBSITES:
                self.say_and_log(f"Opening {target}")
                webbrowser.open(WEBSITES[target])
                return
            if target in APPS:
                self.say_and_log(f"Opening {target}")
                try:
                    subprocess.Popen(os.path.expandvars(APPS[target]))
                except Exception as e:
                    self.say_and_log(f"I couldn't open {target}. Error: {e}")
                return
            self.say_and_log(f"I don't have {target} set up. Add it to the APPS dictionary in the script.")
            return

        if command.startswith("close "):
            target = command.replace("close ", "").strip()
            exe_map = {
                "notepad": "notepad.exe", "calculator": "calculator.exe",
                "chrome": "chrome.exe", "vscode": "Code.exe", "cmd": "cmd.exe",
            }
            exe = exe_map.get(target)
            if exe:
                os.system(f"taskkill /f /im {exe}")
                self.say_and_log(f"Closing {target}")
            else:
                self.say_and_log(f"I don't know the process name for {target}.")
            return

        if command.startswith("search for ") or command.startswith("search "):
            query = command.replace("search for ", "").replace("search ", "").strip()
            self.say_and_log(f"Searching for {query}")
            webbrowser.open(f"https://www.google.com/search?q={query}")
            return

        if "lock" in command and "pc" in command:
            self.say_and_log("Locking your PC")
            os.system("rundll32.exe user32.dll,LockWorkStation")
            return

        if "shutdown pc" in command or "shut down pc" in command:
            self.say_and_log("Say 'confirm shutdown' within the next command to proceed, or ignore to cancel.")
            self.pending_action = "shutdown"
            return

        if command == "confirm shutdown" and getattr(self, "pending_action", None) == "shutdown":
            self.say_and_log("Shutting down the PC now.")
            os.system("shutdown /s /t 5")
            self.pending_action = None
            return

        if "restart pc" in command:
            self.say_and_log("Say 'confirm restart' to proceed, or ignore to cancel.")
            self.pending_action = "restart"
            return

        if command == "confirm restart" and getattr(self, "pending_action", None) == "restart":
            self.say_and_log("Restarting the PC now.")
            os.system("shutdown /r /t 5")
            self.pending_action = None
            return

        if any(word in command for word in ["exit", "quit", "close jarvis"]):
            self.say_and_log("Goodbye!")
            self.root.after(500, self.root.destroy)
            return

        self.say_and_log("I didn't understand that. Try 'open notepad', 'search for cats', or 'what's the time'.")


if __name__ == "__main__":
    root = tk.Tk()
    app = JarvisGUI(root)
    root.mainloop()
