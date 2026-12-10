# Aimlock - aimlock assist script for Free Fire iOS
#
# The point of this script is to LOCK onto the nearest visible enemy
# WITHOUT grabbing the entire frame and doing full-frame template
# matching on every tick.
#
# Current lock methods:
# - color-mask enemy outline to locate visible targets on screen
# - if a target exists, measure the angular offset from the crosshair
# - if the offset is within FOV, drag the screen by the corresponding
#   delta, smoothed over successive frames
#
# iOS has no ADB, so this talks to WebDriverAgent over HTTP instead:
#   - screenshots come from the MJPEG stream (port 9100) or /screenshot
#   - touch injection comes from /wda/dragfromandto (port 8100)
#
# There are more possible methods that can be used, but for now, this
# should work. I'm a bit worried about WDA screenshot latency though.
#
# - Tulip

import os
import sys
import time
import math
import base64
import subprocess
import threading

import cv2
import numpy as np
import requests

# disable if you don't want to see the lock tracing
AIMLOCK_SPAM = True

# --- config mirroring MenuAimbot.cs ---
AIMLOCK_ENABLED   = True
AIMLOCK_SILENT    = False
AIMLOCK_WALLCHECK = False
AIMLOCK_LOCK      = True
AIMLOCK_PREDICT   = True

AIMLOCK_FOV       = 180.0     # max: whole frame is valid
AIMLOCK_SMOOTH    = 1.00      # max: full drag strength
AIMLOCK_HEIGHT    = 2         # 0=body 1=chest 2=head
AIMLOCK_DEVICE    = ""        # unused on iOS, kept for symmetry

AIMLOCK_PREDICT_LEAD = 0.35
AIMLOCK_HZ          = 30
AIMLOCK_SWIPE_MS    = 15      # min swipe duration = snappiest input

# --- WDA endpoints ---
WDA_HOST     = "http://localhost:8100"
WDA_MJPEG    = "http://localhost:9100"
WDA_TIMEOUT  = 5


class Aimlock:
    def __init__(self, device=""):
        self.device = device
        self.wda = WDA_HOST.rstrip("/")
        self.mjpeg_url = WDA_MJPEG.rstrip("/")

        # heuristic state, mirrors AImBlock — maxed
        self.aimbot_heur_max    = 0.99
        self.aimbot_heur_jerk   = 1.00
        self.aimbot_heur_leeway = 0.99

        self.aimbot_heuristic = 0.0
        self.aimbot_target    = None
        self.aimbot_orient_uv = (1.0, 0.0, 0.0)

        self.screen_w = 0
        self.screen_h = 0
        self.crosshair = (0.0, 0.0)

        self._mjpeg_buf = None
        self._mjpeg_lock = threading.Lock()
        self._mjpeg_thread = None

    # ---------- WDA plumbing ----------
    def wda_get(self, path, timeout=WDA_TIMEOUT):
        try:
            r = requests.get(self.wda + path, timeout=timeout)
            if r.status_code == 200:
                return r.json() if r.headers.get("content-type", "").startswith("application/json") else r.content
        except Exception:
            return None

    def wda_post(self, path, payload, timeout=WDA_TIMEOUT):
        try:
            r = requests.post(self.wda + path, json=payload, timeout=timeout)
            return r.status_code == 200
        except Exception:
            return False

    def get_screen_size(self):
        # WDA /window/size returns {"value": {"width": .., "height": .., "scale": ..}}
        info = self.wda_get("/window/size")
        if isinstance(info, dict) and "value" in info:
            v = info["value"]
            try:
                self.screen_w = int(v["width"] * v.get("scale", 1))
                self.screen_h = int(v["height"] * v.get("scale", 1))
                return self.screen_w, self.screen_h
            except Exception:
                pass
        # iPhone 13 fallback (portrait)
        self.screen_w, self.screen_h = 1170, 2532
        return self.screen_w, self.screen_h

    # ---------- MJPEG stream ----------
    def _mjpeg_reader(self):
        try:
            stream = requests.get(self.mjpeg_url, stream=True, timeout=WDA_TIMEOUT)
            boundary = b"--BoundaryString"
            buf = b""
            for chunk in stream.iter_content(chunk_size=4096):
                if not chunk:
                    continue
                buf += chunk
                while True:
                    start = buf.find(b"\r\n\r\n")
                    if start == -1:
                        break
                    header = buf[:start]
                    length = None
                    for line in header.split(b"\r\n"):
                        if line.lower().startswith(b"content-length:"):
                            try:
                                length = int(line.split(b":")[1].strip())
                            except Exception:
                                length = None
                    if length is None:
                        buf = buf[start + 4:]
                        continue
                    total = start + 4 + length
                    if len(buf) < total:
                        break
                    jpg = buf[start + 4:total]
                    arr = np.frombuffer(jpg, dtype=np.uint8)
                    img = cv2.imdecode(arr, cv2.IMREAD_COLOR)
                    if img is not None:
                        with self._mjpeg_lock:
                            self._mjpeg_buf = img
                    buf = buf[total:]
        except Exception as e:
            if AIMLOCK_SPAM:
                print("mjpeg err:", e)

    def start_mjpeg(self):
        if self._mjpeg_thread and self._mjpeg_thread.is_alive():
            return
        self._mjpeg_thread = threading.Thread(target=self._mjpeg_reader, daemon=True)
        self._mjpeg_thread.start()

    def screencap(self):
        # prefer MJPEG frame if available
        with self._mjpeg_lock:
            if self._mjpeg_buf is not None:
                return self._mjpeg_buf.copy()

        data = self.wda_get("/screenshot")
        if isinstance(data, dict) and "value" in data:
            try:
                jpg = base64.b64decode(data["value"])
                arr = np.frombuffer(jpg, dtype=np.uint8)
                return cv2.imdecode(arr, cv2.IMREAD_COLOR)
            except Exception:
                return None
        return None

    # ---------- vector helpers (AImBlock verbatim) ----------
    def sub_vec(self, v1, v2):
        x1, y1, z1 = v1
        x2, y2, z2 = v2
        return ((x1 - x2), (y1 - y2), (z1 - z2))

    def calc_uv(self, v):
        x, y, z = v
        d = (x * x + y * y + z * z) ** 0.5
        if d <= 0.001:
            d = 0.001
        return (x / d, y / d, z / d)

    def dot_product(self, v1, v2):
        x1, y1, z1 = v1
        x2, y2, z2 = v2
        return x1 * x2 + y1 * y2 + z1 * z2

    # ---------- crosshair ----------
    def recalc_crosshair(self):
        cx = self.screen_w / 2.0
        cy = self.screen_h / 2.0
        self.aimbot_orient_uv = self.calc_uv((cx, cy, 1.0))
        self.crosshair = (cx, cy)

    # ---------- target detection ----------
    def find_targets(self, frame):
        hsv = cv2.cvtColor(frame, cv2.COLOR_BGR2HSV)
        low  = np.array([0, 120, 120])
        high = np.array([10, 255, 255])
        mask = cv2.inRange(hsv, low, high)
        mask = cv2.morphologyEx(mask, cv2.MORPH_CLOSE, np.ones((5, 5), np.uint8))

        contours, _ = cv2.findContours(
            mask, cv2.RETR_EXTERNAL, cv2.CHAIN_APPROX_SIMPLE
        )
        boxes = []
        for c in contours:
            x, y, w, h = cv2.boundingRect(c)
            if w * h < 300:
                continue
            if h < w:
                continue
            boxes.append((x, y, w, h))
        return boxes

    def pick_best_target(self, boxes):
        cx, cy = self.crosshair
        best = None
        best_score = 0.0

        fov_half = max(0.0, min(180.0, AIMLOCK_FOV)) / 2.0
        cutoff = math.cos(math.radians(fov_half))

        for (x, y, w, h) in boxes:
            tx = x + w / 2.0
            if AIMLOCK_HEIGHT == 0:
                ty = y + h * 0.85
            elif AIMLOCK_HEIGHT == 1:
                ty = y + h * 0.45
            else:
                ty = y + h * 0.15

            v = self.calc_uv(self.sub_vec((tx, ty, 1.0), (cx, cy, 1.0)))
            score = self.dot_product(v, self.aimbot_orient_uv)

            if score < cutoff:
                continue

            if score > best_score:
                best_score = score
                best = (tx, ty)

        return best, best_score

    # ---------- lock action ----------
    def drag(self, dx, dy, ms=AIMLOCK_SWIPE_MS):
        """
        WDA /wda/dragfromandto — duration in SECONDS, not ms.
        """
        if dx == 0 and dy == 0:
            return
        x0, y0 = self.crosshair
        x1, y1 = int(x0 + dx), int(y0 + dy)
        duration = max(0.005, ms / 1000.0)
        payload = {
            "fromX": int(x0),
            "fromY": int(y0),
            "toX":   x1,
            "toY":   y1,
            "duration": duration,
        }
        self.wda_post("/wda/dragfromandto", payload)

    def aimlock_try_lock(self, dx, dy):
        cx, cy = self.crosshair
        mag = (dx * dx + dy * dy) ** 0.5
        if mag <= 0.001:
            return

        factor = AIMLOCK_SMOOTH
        if AIMLOCK_SILENT:
            factor *= 0.45

        step_dx = dx * factor
        step_dy = dy * factor

        if AIMLOCK_PREDICT and self.aimbot_target is not None:
            pdx = cx - self.aimbot_target[0]
            pdy = cy - self.aimbot_target[1]
            step_dx += pdx * AIMLOCK_PREDICT_LEAD
            step_dy += pdy * AIMLOCK_PREDICT_LEAD

        ms = AIMLOCK_SWIPE_MS if not AIMLOCK_SILENT else max(10, AIMLOCK_SWIPE_MS - 5)
        self.drag(step_dx, step_dy, ms=ms)

    # ---------- main loop ----------
    def tick(self):
        if not AIMLOCK_ENABLED:
            return

        self.get_screen_size()
        self.recalc_crosshair()

        frame = self.screencap()
        if frame is None:
            return

        boxes = self.find_targets(frame)
        if not boxes:
            self.aimbot_target = None
            self.aimbot_heuristic *= 0.5
            return

        target, score = self.pick_best_target(boxes)
        if target is None:
            return

        oldtarget = self.aimbot_target
        cx, cy = self.crosshair
        dx = target[0] - cx
        dy = target[1] - cy

        if oldtarget is not None and oldtarget != target and score < self.aimbot_heur_leeway:
            self.aimbot_heuristic += (
                (score - self.aimbot_heuristic) * self.aimbot_heur_jerk
            )
            if AIMLOCK_SPAM:
                print("Lock jerk: %.5f -> %.5f" % (score, self.aimbot_heuristic))

        self.aimbot_target = target

        if AIMLOCK_SPAM:
            print("Lock on %s d=(%.1f, %.1f)" % (target, dx, dy))

        self.aimlock_try_lock(dx, dy)

    def run(self, hz=AIMLOCK_HZ):
        self.start_mjpeg()
        period = 1.0 / hz
        while True:
            t0 = time.time()
            try:
                self.tick()
            except KeyboardInterrupt:
                break
            except Exception as e:
                if AIMLOCK_SPAM:
                    print("tick err:", e)
            dt = time.time() - t0
            if dt < period:
                time.sleep(period - dt)


if __name__ == "__main__":
    device = ""
    if len(sys.argv) > 1:
        device = sys.argv[1]

    a = Aimlock(device)
    a.run()