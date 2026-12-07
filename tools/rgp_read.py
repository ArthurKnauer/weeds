#!/usr/bin/env python3
"""Read an RGP capture as JSON by driving Radeon GPU Profiler out of sight.

RGP has no export, so this runs it on a virtual X display (Xvfb, in a
private D-Bus session) and reads its widgets through the accessibility
interface (AT-SPI): tables and trees come out as text. Clicks that RGP
must see as real (selecting an event) go to the virtual display through
XTest. Nothing appears on the screen; your RGP settings are untouched
(RGP gets a temporary HOME).

AMD's bundled Qt is built without the AT-SPI bridge, so RGP runs on the
system's Qt 6 (LD_LIBRARY_PATH; RGP uses RUNPATH, Qt 6 is binary
compatible within 6.x). Needs: Xvfb, dbus-run-session, at-spi2-core,
python3-pyatspi, libXtst, the system Qt 6, and RGP (`--rgp`, default
~/apps/rdts/RadeonGPUProfiler; Linux suite from gpuopen.com).

Usage:
  tools/rgp_read.py events CAPTURE.rgp [--out FILE]
      every event: id, name, duration, work duration (Most expensive events)
  tools/rgp_read.py event CAPTURE.rgp ID [--filter TEXT] [--stage FS] [--out FILE] [--shot DIR]
      one event: side panel, and Instruction timing for a stage (--stage,
      default FS; an event without it shows the stage RGP picks): every ISA row and a
      summary of the instruction cost by kind. --filter narrows the event
      tree first (a pipeline hash or name; default the event's name).

See docs/rgp-profiling.md.
"""
import argparse
import collections
import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import time

DEFAULT_RGP = pathlib.Path.home() / "apps/rdts/RadeonGPUProfiler"


# ---- pure helpers (unit tested) -------------------------------------------

def instruction_kind(opcode, operands):
    """Bucket an ISA row of RGP's Instruction timing for the cost summary."""
    if opcode == "s_waitcnt":
        kinds = [k for k in ("vmcnt", "lgkmcnt", "expcnt", "vscnt") if k in operands]
        return "wait " + "+".join(kinds) if kinds else "wait"
    if opcode.startswith("s_waitcnt_"):
        return "wait " + opcode[len("s_waitcnt_"):]
    if opcode.startswith("v_"):
        return "VALU"
    if opcode.startswith(("image_", "buffer_", "global_", "tbuffer_", "flat_", "scratch_")):
        return "VMEM issue"
    if opcode.startswith(("s_load", "s_buffer_load")):
        return "SMEM issue"
    if opcode.startswith("ds_"):
        return "LDS"
    if opcode.startswith("exp"):
        return "export"
    if opcode.startswith("s_"):
        return "SALU/branch"
    return "other"


def summarize(rows):
    """Instruction cost (% of the shader's issue latency) and count per kind."""
    cost = collections.Counter()
    count = collections.Counter()
    for r in rows:
        if not r.get("cost"):
            continue
        k = instruction_kind(r["opcode"], r["operands"])
        cost[k] += r["cost"]
        count[k] += 1
    return [{"kind": k, "cost_pct": round(c, 2), "instructions": count[k]} for k, c in cost.most_common()]


def parse_number(text):
    """'254.482 μs' -> 254.482, '1,234' -> 1234.0, '298 clk' -> 298.0, '' -> None."""
    m = re.search(r"-?[\d,]*\.?\d+", text or "")
    return float(m.group(0).replace(",", "")) if m else None


def instruction_rows(cells):
    """RGP's Instruction timing tree rows (lists of cell text) as dicts; block labels dropped."""
    out = []
    for c in cells:
        if len(c) < 6 or not c[3]:
            continue
        out.append({"line": int(c[0]) if c[0].isdigit() else c[0], "opcode": c[1], "operands": c[2],
                    "hits": parse_number(c[3]), "cost": parse_number(c[4]), "latency_clk": parse_number(c[5])})
    return out


# ---- outer: set up the virtual display and run ourselves inside it ----------

def run_outer(args, argv):
    rgp = pathlib.Path(args.rgp).expanduser()
    if not rgp.exists():
        sys.exit(f"rgp_read: RGP not found at {rgp} (--rgp)")
    for tool in ("dbus-run-session", "xvfb-run", "import"):
        if not shutil.which(tool):
            sys.exit(f"rgp_read: needs {tool}")
    home = tempfile.mkdtemp(prefix="rgp_read_home_")
    inner = [sys.executable, "-I", os.path.abspath(__file__), "--inner", "--home", home] + argv
    script = ("export QT_NO_XDG_DESKTOP_PORTAL=1; "
              "/usr/libexec/at-spi-bus-launcher --launch-immediately & sleep 2; "
              "/usr/libexec/at-spi2-registryd >/dev/null 2>&1 & sleep 1; "
              + " ".join(_quote(a) for a in inner) + "; status=$?; kill $(jobs -p) 2>/dev/null; exit $status")
    try:
        proc = subprocess.run(["dbus-run-session", "--", "xvfb-run", "-a", "-s", "-screen 0 1920x1080x24",
                               "sh", "-c", script], stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True,
                              timeout=args.timeout)
    finally:
        shutil.rmtree(home, ignore_errors=True)
    sys.stdout.write(proc.stdout)
    if proc.returncode:
        noise = ("dbus-daemon[", "SpiRegistry daemon", "A connection to the bus can't be made")
        sys.stderr.write("".join(l + "\n" for l in proc.stderr.splitlines() if not l.startswith(noise)))
    return proc.returncode


def _quote(a):
    return "'" + a.replace("'", "'\\''") + "'"


# ---- inner: drive RGP -------------------------------------------------------

class Rgp:
    def __init__(self, rgp, capture, home):
        import ctypes
        import pyatspi
        self.at = pyatspi
        env = dict(os.environ, HOME=home, XDG_CONFIG_HOME=os.path.join(home, ".config"),
                   LD_LIBRARY_PATH="/usr/lib64:" + str(pathlib.Path(rgp).parent / "lib"),
                   QT_PLUGIN_PATH="/usr/lib64/qt6/plugins", QT_QPA_PLATFORM="xcb",
                   QT_LINUX_ACCESSIBILITY_ALWAYS_ON="1", QT_ACCESSIBILITY="1")
        self.proc = subprocess.Popen([str(rgp), str(capture)], env=env,
                                     stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self._x11 = ctypes.CDLL("libX11.so.6")
        self._xtst = ctypes.CDLL("libXtst.so.6")
        self._x11.XOpenDisplay.restype = ctypes.c_void_p
        self._dpy = ctypes.c_void_p(self._x11.XOpenDisplay(None))
        self.app = self._wait(self._find_app, 90, "RGP did not start")
        # Loaded once the event tabs and the frame's title exist.
        self._wait(lambda: self._tab("EVENTS"), 90, "RGP did not load the capture")
        time.sleep(3)

    def close(self):
        self.proc.terminate()
        try:
            self.proc.wait(10)
        except subprocess.TimeoutExpired:
            self.proc.kill()

    # -- tree access
    def _find_app(self):
        d = self.at.Registry.getDesktop(0)
        for i in range(d.childCount):
            x = d.getChildAtIndex(i)
            if x is not None and x.name == "RadeonGPUProfiler" and x.childCount:
                return x
        return None

    @staticmethod
    def _wait(fn, seconds, error):
        end = time.time() + seconds
        while time.time() < end:
            v = fn()
            if v:
                return v
            time.sleep(0.5)
        raise RuntimeError(error)

    def walk(self):
        stack = [self.app]
        while stack:
            x = stack.pop()
            if x is None:
                continue
            yield x
            try:
                if x.getRoleName() in ("table", "tree table", "tree"):
                    continue
                stack.extend(x.getChildAtIndex(i) for i in reversed(range(x.childCount)))
            except Exception:
                pass

    def showing(self, x):
        try:
            return x.getState().contains(self.at.STATE_SHOWING)
        except Exception:
            return False

    def visible(self, roles):
        return [x for x in self.walk() if x.getRoleName() in roles and self.showing(x)]

    def positioned_labels(self):
        out = []
        for x in self.visible(("label",)):
            if x.name:
                e = x.queryComponent().getExtents(self.at.DESKTOP_COORDS)
                out.append((x.name, e.x, e.y + e.height // 2))
        return out

    def labels(self):
        return [x.name for x in self.visible(("label",)) if x.name]

    def _tab(self, name):
        for x in self.walk():
            if x.getRoleName() == "page tab" and x.name == name:
                return x
        return None

    def open_tab(self, name):
        t = self._wait(lambda: self._tab(name), 30, f"no tab {name!r}")
        t.queryAction().doAction(0)
        time.sleep(1.5)

    @staticmethod
    def table_rows(x):
        t = x.queryTable()
        headers = [t.getColumnDescription(c) for c in range(t.nColumns)]
        rows = [[(t.getAccessibleAt(r, c).name or "") for c in range(t.nColumns)] for r in range(t.nRows)]
        return headers, rows

    # -- input on the virtual display
    def click(self, x):
        e = x.queryComponent().getExtents(self.at.DESKTOP_COORDS)
        cx, cy = e.x + min(e.width // 2, 60), e.y + e.height // 2
        self._xtst.XTestFakeMotionEvent(self._dpy, -1, cx, cy, 0)
        self._x11.XFlush(self._dpy)
        time.sleep(0.2)
        for press in (1, 0):
            self._xtst.XTestFakeButtonEvent(self._dpy, 1, press, 0)
            self._x11.XFlush(self._dpy)
            time.sleep(0.08)
        time.sleep(1.5)

    def drag(self, x0, y0, x1, y1):
        self._xtst.XTestFakeMotionEvent(self._dpy, -1, int(x0), int(y0), 0)
        self._x11.XFlush(self._dpy)
        time.sleep(0.2)
        self._xtst.XTestFakeButtonEvent(self._dpy, 1, 1, 0)
        self._x11.XFlush(self._dpy)
        for k in range(1, 21):
            self._xtst.XTestFakeMotionEvent(self._dpy, -1, int(x0 + (x1 - x0) * k / 20), int(y0 + (y1 - y0) * k / 20), 0)
            self._x11.XFlush(self._dpy)
            time.sleep(0.02)
        self._xtst.XTestFakeButtonEvent(self._dpy, 1, 0, 0)
        self._x11.XFlush(self._dpy)
        time.sleep(1)

    @staticmethod
    def pixel_row(x, y, width):
        """RGB of a one-pixel strip of the virtual screen (ImageMagick)."""
        txt = subprocess.run(["import", "-window", "root", "-crop", f"{width}x1+{x}+{y}", "txt:-"],
                             capture_output=True, text=True).stdout
        px = []
        for line in txt.splitlines()[1:]:
            m = re.search(r"\((\d+),(\d+),(\d+)", line)
            if m:
                px.append(tuple(int(v) for v in m.groups()))
        return px

    def screenshot(self, path):
        subprocess.run(["import", "-window", "root", str(path)], check=False)

    # -- views
    def events(self):
        self.open_tab("OVERVIEW")
        item = self._wait(lambda: next((x for x in self.visible(("list item",)) if x.name == "Most expensive events"), None),
                          20, "no 'Most expensive events'")
        self.click(item)
        # The table lists the histogram region a double slider selects (the costliest
        # buckets by default). Its handles aren't accessible: find the left one by its
        # colour on the slider's row and drag it to the start.
        for sl in self.visible(("slider",)):
            e = sl.queryComponent().getExtents(self.at.DESKTOP_COORDS)
            y = e.y + e.height // 2
            blue = [x for x, (r, g, b) in enumerate(self.pixel_row(e.x, y, e.width)) if b > 150 and r < 120]
            if blue:
                self.drag(e.x + blue[0], y, e.x, y)
        time.sleep(2)
        for x in self.visible(("table",)):
            headers, rows = self.table_rows(x)
            if "Event ID" in headers and "Duration" in headers:
                col = {h: i for i, h in enumerate(headers)}
                return [{"id": int(r[col["Event ID"]]), "event": r[col["Event"]],
                         "duration_us": parse_number(r[col["Duration"]]),
                         "work_duration_us": parse_number(r[col["Work duration"]]) if "Work duration" in col else None,
                         "queue": r[col["Queue"]] if "Queue" in col else None,
                         "user_event": r[col["User Event"]] if "User Event" in col else None}
                        for r in rows if r[col["Event ID"]].isdigit()]
        raise RuntimeError("no events table")

    def select_event(self, event_id, filter_text):
        self.open_tab("EVENTS")
        self.open_tab("Event timing")
        box = self._wait(lambda: next((x for x in self.visible(("text",)) if x.description == "Filter event tree..."), None),
                         20, "no event filter box")
        box.queryEditableText().setTextContents(filter_text)
        time.sleep(2)

        def find():
            for tree in self.visible(("tree", "tree table")):
                t = tree.queryTable()
                for r in range(t.nRows):
                    c = t.getAccessibleAt(r, 0)
                    if c is not None and (c.name or "").startswith(f"{event_id} "):
                        return c
            return None
        cell = self._wait(find, 20, f"event {event_id} not in the event tree (filter {filter_text!r})")
        name = cell.name
        self.click(cell)
        self._wait(lambda: (name in self.labels()) or None, 10, "event did not get selected")
        return name

    def panel_tables(self):
        """The visible tables other than the event tree, as {first header: rows as dicts}."""
        out = {}
        for x in self.visible(("table",)):
            headers, rows = self.table_rows(x)
            if headers:
                out[headers[0] or "table"] = [dict(zip(headers, r)) for r in rows]
        return out

    def instruction_timing(self, event_name, stage):
        """Rows of Instruction timing for the selected event, checked to be that event's;
        the requested stage if the event has it, else the stage RGP shows."""
        self.open_tab("Instruction timing")
        self._wait(lambda: (event_name in self.labels()) or None, 20,
                   f"Instruction timing does not show {event_name!r}")
        buttons = {x.name: x for x in self.visible(("push button", "toggle button", "button", "check box"))
                   if x.name in STAGE_SHADER}
        want = STAGE_SHADER.get(stage)
        if want and stage in buttons and want not in self.labels():
            self.click(buttons[stage])
            try:
                self._wait(lambda: (want in self.labels()) or None, 8, "")
            except RuntimeError:
                pass  # the event has no such stage: keep the one RGP shows
        time.sleep(1)
        rows = []
        for tree in self.visible(("tree", "tree table")):
            headers, cells = self.table_rows(tree)
            if "Opcode" in headers:
                rows = instruction_rows(cells)
        if not rows:
            raise RuntimeError("no instruction rows (no instruction timing for this event?)")
        return rows

    def scroll_side_panel_to_end(self):
        """Scroll the right-hand panel down (the hardware utilization bars sit at its bottom)."""
        for sb in self.visible(("scroll bar",)):
            try:
                e = sb.queryComponent().getExtents(self.at.DESKTOP_COORDS)
                if e.height > e.width and e.x > 1400:
                    v = sb.queryValue()
                    v.currentValue = v.maximumValue
            except Exception:
                pass
        time.sleep(1)


WORKLOAD_KEYS = ["Start time", "End time", "Duration", "Work duration", "Hardware context",
                 "Input primitives", "Input primitives per instance", "Shaded vertices", "Shaded control points",
                 "Tessellated vertices", "Shaded primitives", "Shaded expanded vertices", "Shaded pixels",
                 "Total wavefronts", "Total threads", "PrimS wavefronts", "PS wavefronts", "CS wavefronts",
                 "SurfS wavefronts", "VS wavefronts", "ES+GS wavefronts", "LS+HS wavefronts"]


def panel_pairs(items, keys):
    """Values for known keys from positioned labels [(text, x, y)]: the nearest label to the
    right on the same row ('Duration' ... '254.482 μs'). The accessibility tree doesn't list
    labels in screen order, so neighbours in the list are not neighbours on screen."""
    out = {}
    for text, x, y in items:
        if text not in keys or text in out:
            continue
        right = [(vx - x, v) for v, vx, vy in items if abs(vy - y) <= 4 and vx > x and v not in keys]
        if right:
            out[text] = min(right)[1]
    return out


def run_inner(args):
    rgp = Rgp(pathlib.Path(args.rgp).expanduser(), pathlib.Path(args.capture).resolve(), args.home)
    try:
        return _inner_commands(args, rgp)
    except Exception:
        shot = pathlib.Path(tempfile.gettempdir()) / "rgp_read_failure.png"
        rgp.screenshot(shot)
        print(f"rgp_read: failed; the virtual screen at that moment: {shot}", file=sys.stderr)
        raise
    finally:
        rgp.close()


STAGE_SHADER = {"VS": "Vertex shader", "TCS": "Hull shader", "TES": "Domain shader", "GS": "Geometry shader",
                "FS": "Fragment shader", "CS": "Compute shader", "RT": "Ray tracing shader"}
SHADER_STAT_KEYS = ["Shader duration:", "Wavefronts:", "Theoretical occupancy:", "Vector registers:",
                    "Scalar registers:", "Local data share size:"]


def lanes_per_wave(workload):
    """Shaded pixels per pixel-shader wave (of 64 lanes), when the panel has both."""
    pixels = parse_number(workload.get("Shaded pixels"))
    waves = parse_number((workload.get("PS wavefronts") or "").split("(")[0])
    return round(pixels / waves, 2) if pixels and waves else None


def _inner_commands(args, rgp):
    if args.command == "events":
        result = {"capture": args.capture, "events": rgp.events()}
    else:
        filter_text = args.filter
        if not filter_text:
            events = {e["id"]: e for e in rgp.events()}
            if args.id not in events:
                raise RuntimeError(f"no event {args.id}")
            filter_text = events[args.id]["event"]
        name = rgp.select_event(args.id, filter_text)
        workload = panel_pairs(rgp.positioned_labels(), WORKLOAD_KEYS)
        tables = rgp.panel_tables()
        if args.shot:
            rgp.screenshot(pathlib.Path(args.shot) / f"event{args.id}-panel.png")
        rows = rgp.instruction_timing(name, args.stage)
        positioned = rgp.positioned_labels()
        if args.shot:
            rgp.screenshot(pathlib.Path(args.shot) / f"event{args.id}-instruction-timing.png")
            rgp.scroll_side_panel_to_end()
            rgp.screenshot(pathlib.Path(args.shot) / f"event{args.id}-instruction-timing-end.png")
        stats = {k.rstrip(":"): v for k, v in panel_pairs(positioned, SHADER_STAT_KEYS).items()}
        shader = next((t for t, _, _ in positioned if t in STAGE_SHADER.values()), None)
        # The analysed waves are a sample of the stage's waves: check they are this event's.
        analysed = re.match(r"([\d,]+) out of ([\d,]+) analyzed", stats.get("Wavefronts", ""))
        stage_waves = {"Fragment shader": "PS wavefronts", "Compute shader": "CS wavefronts"}.get(shader)
        if analysed and stage_waves and workload.get(stage_waves):
            if parse_number(analysed.group(2)) != parse_number(workload[stage_waves].split("(")[0]):
                raise RuntimeError(f"Instruction timing's waves ({analysed.group(2)}) are not this event's "
                                   f"{stage_waves} ({workload[stage_waves]})")
        result = {"capture": args.capture, "event": name, "workload": workload,
                  "pixels_per_ps_wave": lanes_per_wave(workload), "stages": tables.get("API Shader"),
                  "shader": shader, "shader_statistics": stats, "summary": summarize(rows),
                  "instructions": rows}
    text = json.dumps(result, indent=1, ensure_ascii=False)
    if args.out:
        pathlib.Path(args.out).write_text(text)
        print(f"wrote {args.out}")
    else:
        print(text)
    return 0


def main(argv):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--inner", action="store_true", help=argparse.SUPPRESS)
    ap.add_argument("--home", help=argparse.SUPPRESS)
    ap.add_argument("--rgp", default=os.environ.get("RGP", str(DEFAULT_RGP)))
    ap.add_argument("--timeout", type=int, default=600)
    sub = ap.add_subparsers(dest="command", required=True)
    e = sub.add_parser("events")
    e.add_argument("capture")
    e.add_argument("--out")
    v = sub.add_parser("event")
    v.add_argument("capture")
    v.add_argument("id", type=int)
    v.add_argument("--filter")
    v.add_argument("--stage", default="FS")
    v.add_argument("--out")
    v.add_argument("--shot")
    args = ap.parse_args(argv)
    if args.inner:
        return run_inner(args)
    return run_outer(args, argv)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
