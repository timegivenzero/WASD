using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using ExileCore;
using ExileCore.Shared.Enums;
using ImGuiNET;
using SharpDX;
using Vector2 = SharpDX.Vector2;
using Vector3 = SharpDX.Vector3;
using NVec2 = System.Numerics.Vector2;
using NVec4 = System.Numerics.Vector4;

namespace WASD
{
    public class WASD : BaseSettingsPlugin<WASDSettings>
    {
        // ── WinAPI ────────────────────────────────────────────────────────
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT pt);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint n, INPUT[] p, int cb);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int n);

        private const int SM_CXSCREEN = 0, SM_CYSCREEN = 1;

        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public MOUSEINPUT mi; }

        private const uint MOUSEEVENTF_MOVE      = 0x0001;
        private const uint MOUSEEVENTF_LEFTDOWN  = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP    = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP   = 0x0010;
        private const uint MOUSEEVENTF_ABSOLUTE  = 0x8000;

        // ── State ─────────────────────────────────────────────────────────
        private DateTime _lastMoveTime = DateTime.MinValue;
        private bool _wasdActive = false;

        // ── Input helpers ─────────────────────────────────────────────────
        private static bool IsKeyDown(Keys key) => (GetAsyncKeyState((int)key) & 0x8000) != 0;

        private static (int ax, int ay) ToAbsolute(int x, int y)
        {
            int sw = GetSystemMetrics(SM_CXSCREEN), sh = GetSystemMetrics(SM_CYSCREEN);
            return ((int)Math.Round((double)x * 65535 / (sw - 1)),
                    (int)Math.Round((double)y * 65535 / (sh - 1)));
        }

        private static void MoveCursorTo(int x, int y)
        {
            var (ax, ay) = ToAbsolute(x, y);
            SendInput(1, new[] { new INPUT { type = 0, mi = new MOUSEINPUT { dx = ax, dy = ay, dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE } } }, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendClick(bool useLeft)
        {
            uint dn = useLeft ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_RIGHTDOWN;
            uint up = useLeft ? MOUSEEVENTF_LEFTUP   : MOUSEEVENTF_RIGHTUP;
            SendInput(2, new[] {
                new INPUT { type = 0, mi = new MOUSEINPUT { dwFlags = dn } },
                new INPUT { type = 0, mi = new MOUSEINPUT { dwFlags = up } }
            }, Marshal.SizeOf(typeof(INPUT)));
        }

        private void SmoothMoveCursor(int x0, int y0, int x1, int y1)
        {
            int steps = Settings.CursorSteps.Value, delay = Settings.CursorStepDelayMs.Value;
            var rng = new Random();
            for (int i = 1; i <= steps; i++)
            {
                double e = (1.0 - Math.Cos(((double)i / steps) * Math.PI)) / 2.0;
                int jx = i < steps ? rng.Next(-1, 2) : 0;
                int jy = i < steps ? rng.Next(-1, 2) : 0;
                MoveCursorTo((int)Math.Round(x0 + (x1 - x0) * e) + jx,
                             (int)Math.Round(y0 + (y1 - y0) * e) + jy);
                if (delay > 0) Thread.Sleep(delay);
            }
        }

        private Vector2 GetScreenTarget(bool w, bool a, bool s, bool d)
        {
            var player = GameController.Player;
            if (player == null) return Vector2.Zero;
            var o = player.Pos;
            var cam = GameController.Game.IngameState.Camera;
            var so = cam.WorldToScreen(o);
            var se = cam.WorldToScreen(new Vector3(o.X + 1f, o.Y,      o.Z));
            var sn = cam.WorldToScreen(new Vector3(o.X,      o.Y - 1f, o.Z));
            var ev = Vector2.Normalize(new Vector2(se.X - so.X, se.Y - so.Y));
            var nv = Vector2.Normalize(new Vector2(sn.X - so.X, sn.Y - so.Y));
            var dir = Vector2.Zero;
            if (w) dir += nv; if (s) dir -= nv;
            if (d) dir += ev; if (a) dir -= ev;
            if (dir == Vector2.Zero) return Vector2.Zero;
            dir = Vector2.Normalize(dir);
            float dist = Settings.MoveDistance.Value;
            return new Vector2(so.X + dir.X * dist, so.Y + dir.Y * dist);
        }

        // ── Lifecycle ─────────────────────────────────────────────────────
        public override bool Initialise() { Name = "WASD Movement"; return true; }

        public override Job Tick()
        {
            if (!Settings.Enable.Value) return null;
            if (GameController.Game.IngameState.IngameUi.ChatTitlePanel?.IsVisible == true) return null;
            bool w = IsKeyDown(Settings.KeyForward.Value),  a = IsKeyDown(Settings.KeyLeft.Value),
                 s = IsKeyDown(Settings.KeyBackward.Value), d = IsKeyDown(Settings.KeyRight.Value);
            if (w || a || s || d) { _wasdActive = true;  TryMove(w, a, s, d); }
            else if (_wasdActive) { _wasdActive = false; }
            return null;
        }

        private void TryMove(bool w, bool a, bool s, bool d)
        {
            var now = DateTime.Now;
            if ((now - _lastMoveTime).TotalMilliseconds < Settings.MoveIntervalMs.Value) return;
            var t = GetScreenTarget(w, a, s, d);
            if (t == Vector2.Zero) return;
            var win = GameController.Window.GetWindowRectangle();
            int m = 10;
            int tx = (int)Math.Max(win.X + m, Math.Min(win.Right  - m, t.X));
            int ty = (int)Math.Max(win.Y + m, Math.Min(win.Bottom - m, t.Y));
            bool left = Settings.MoveButton.Value == "LeftClick";
            GetCursorPos(out POINT cur);
            SmoothMoveCursor(cur.X, cur.Y, tx, ty);
            SendClick(left);
            if (!Settings.MoveCursor.Value) SetCursorPos(cur.X, cur.Y);
            _lastMoveTime = now;
        }

        // ── Custom Settings UI ────────────────────────────────────────────
        public override void DrawSettings()
        {
            NVec4 orange  = new NVec4(0.98f, 0.55f, 0.10f, 1.00f);
            NVec4 orangeD = new NVec4(0.98f, 0.55f, 0.10f, 0.18f);
            NVec4 green   = new NVec4(0.22f, 0.87f, 0.47f, 1.00f);
            NVec4 greenD  = new NVec4(0.22f, 0.87f, 0.47f, 0.18f);
            NVec4 blue    = new NVec4(0.28f, 0.65f, 1.00f, 1.00f);
            NVec4 blueD   = new NVec4(0.28f, 0.65f, 1.00f, 0.18f);
            NVec4 purple  = new NVec4(0.72f, 0.42f, 1.00f, 1.00f);
            NVec4 purpleD = new NVec4(0.72f, 0.42f, 1.00f, 0.18f);
            NVec4 muted   = new NVec4(0.50f, 0.50f, 0.50f, 1.00f);

            NVec4 A(NVec4 c, float a) => new NVec4(c.X, c.Y, c.Z, a);

            float W = ImGui.GetContentRegionAvail().X;

            // ── Banner (no BeginChild — just styled text) ─────────────────
            ImGui.PushStyleColor(ImGuiCol.Text, orange);
            ImGui.SetWindowFontScale(1.2f);
            ImGui.Text("  WASD MOVEMENT");
            ImGui.SetWindowFontScale(1f);
            ImGui.PopStyleColor();
            ImGui.PushStyleColor(ImGuiCol.Text, muted);
            ImGui.Text("  Keyboard-driven movement for Path of Exile");
            ImGui.PopStyleColor();
            ImGui.Spacing();

            // ── Enable row ────────────────────────────────────────────────
            bool en = Settings.Enable.Value;
            ImGui.PushStyleColor(ImGuiCol.Text, en ? green : muted);
            ImGui.Text(en ? "  \u25cf  ACTIVE" : "  \u25cb  DISABLED");
            ImGui.PopStyleColor();
            ImGui.SameLine(W - 48);
            ImGui.PushStyleColor(ImGuiCol.FrameBg,        en ? greenD : A(muted, 0.15f));
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, greenD);
            ImGui.PushStyleColor(ImGuiCol.CheckMark,      green);
            if (ImGui.Checkbox("##en", ref en)) Settings.Enable.Value = en;
            ImGui.PopStyleColor(3);
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            // ── Helpers ───────────────────────────────────────────────────
            void Header(string t, NVec4 c)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, c);
                ImGui.Text("  " + t);
                ImGui.PopStyleColor();
                ImGui.PushStyleColor(ImGuiCol.Separator, c);
                ImGui.Separator();
                ImGui.PopStyleColor();
                ImGui.Spacing();
            }

            void Row(string label, string hint, System.Action widget)
            {
                float rw = ImGui.GetContentRegionAvail().X;
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 8);
                ImGui.Text(label);
                if (hint.Length > 0) { ImGui.SameLine(); ImGui.PushStyleColor(ImGuiCol.Text, muted); ImGui.Text("  " + hint); ImGui.PopStyleColor(); }
                ImGui.SameLine(rw - 178);
                ImGui.SetNextItemWidth(168);
                widget();
                ImGui.Spacing();
            }

            void Toggle(string label, string hint, ref bool val, NVec4 c)
            {
                float rw = ImGui.GetContentRegionAvail().X;
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 8);
                ImGui.PushStyleColor(ImGuiCol.Text, val ? c : muted);
                ImGui.Text("  " + (val ? "\u25cf" : "\u25cb") + "  " + label);
                ImGui.PopStyleColor();
                if (hint.Length > 0) { ImGui.SameLine(); ImGui.PushStyleColor(ImGuiCol.Text, muted); ImGui.Text(hint); ImGui.PopStyleColor(); }
                ImGui.SameLine(rw - 48);
                ImGui.PushStyleColor(ImGuiCol.FrameBg,        val ? A(c, 0.2f) : A(muted, 0.12f));
                ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, A(c, 0.3f));
                ImGui.PushStyleColor(ImGuiCol.CheckMark,      c);
                ImGui.Checkbox("##" + label, ref val);
                ImGui.PopStyleColor(3);
                ImGui.Spacing();
            }

            void KeyBtn(string k, bool lit)
            {
                NVec4 fb = lit ? orange : A(muted, 0.18f);
                NVec4 ft = lit ? new NVec4(0, 0, 0, 1) : new NVec4(0.8f, 0.8f, 0.8f, 1);
                ImGui.PushStyleColor(ImGuiCol.Button,        fb);
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, fb);
                ImGui.PushStyleColor(ImGuiCol.ButtonActive,  fb);
                ImGui.PushStyleColor(ImGuiCol.Text,          ft);
                ImGui.Button(k, new NVec2(40, 34));
                ImGui.PopStyleColor(4);
            }

            // ── KEY BINDINGS ──────────────────────────────────────────────
            Header("KEY BINDINGS", orange);

            bool kW = IsKeyDown(Settings.KeyForward.Value),  kA = IsKeyDown(Settings.KeyLeft.Value),
                 kS = IsKeyDown(Settings.KeyBackward.Value), kD = IsKeyDown(Settings.KeyRight.Value);

            float cx = (W - 128) / 2f;
            ImGui.SetCursorPosX(cx + 44);
            KeyBtn(Settings.KeyForward.Value.ToString(), kW);
            ImGui.SetCursorPosX(cx);
            KeyBtn(Settings.KeyLeft.Value.ToString(),    kA); ImGui.SameLine(0, 4);
            KeyBtn(Settings.KeyBackward.Value.ToString(), kS); ImGui.SameLine(0, 4);
            KeyBtn(Settings.KeyRight.Value.ToString(),   kD);
            ImGui.Spacing(); ImGui.Spacing();

            ImGui.PushStyleColor(ImGuiCol.FrameBg,        orangeD);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, A(orange, 0.3f));
            Row("Forward  (North)", "", () => { int v = (int)Settings.KeyForward.Value;  if (ImGui.InputInt("##kW", ref v, 0)) Settings.KeyForward.Value  = (Keys)v; });
            Row("Backward (South)", "", () => { int v = (int)Settings.KeyBackward.Value; if (ImGui.InputInt("##kS", ref v, 0)) Settings.KeyBackward.Value = (Keys)v; });
            Row("Left     (West)",  "", () => { int v = (int)Settings.KeyLeft.Value;     if (ImGui.InputInt("##kA", ref v, 0)) Settings.KeyLeft.Value     = (Keys)v; });
            Row("Right    (East)",  "", () => { int v = (int)Settings.KeyRight.Value;    if (ImGui.InputInt("##kD", ref v, 0)) Settings.KeyRight.Value    = (Keys)v; });
            ImGui.PopStyleColor(2);
            ImGui.Spacing();

            // ── MOVEMENT ──────────────────────────────────────────────────
            Header("MOVEMENT", blue);

            ImGui.PushStyleColor(ImGuiCol.SliderGrab,       blue);
            ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, A(blue, 0.8f));
            ImGui.PushStyleColor(ImGuiCol.FrameBg,          blueD);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered,   A(blue, 0.28f));
            Row("Move Distance", "px", () => { int v = Settings.MoveDistance.Value;   if (ImGui.SliderInt("##dist", ref v, 50, 600)) Settings.MoveDistance.Value   = v; });
            Row("Move Interval", "ms", () => { int v = Settings.MoveIntervalMs.Value; if (ImGui.SliderInt("##ms",   ref v, 100, 300)) Settings.MoveIntervalMs.Value = v; });
            ImGui.PopStyleColor(4);

            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + 8);
            ImGui.Text("Move Button");
            ImGui.SameLine(W - 178);
            ImGui.SetNextItemWidth(168);
            bool isL = Settings.MoveButton.Value == "LeftClick";
            ImGui.PushStyleColor(ImGuiCol.FrameBg,        blueD);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, A(blue, 0.28f));
            ImGui.PushStyleColor(ImGuiCol.Header,         A(blue, 0.35f));
            ImGui.PushStyleColor(ImGuiCol.HeaderHovered,  A(blue, 0.5f));
            if (ImGui.BeginCombo("##btn", isL ? "Left Click" : "Right Click"))
            {
                if (ImGui.Selectable("Right Click", !isL)) Settings.MoveButton.Value = "RightClick";
                if (ImGui.Selectable("Left Click",   isL)) Settings.MoveButton.Value = "LeftClick";
                ImGui.EndCombo();
            }
            ImGui.PopStyleColor(4);
            ImGui.Spacing(); ImGui.Spacing();

            // ── HUMANIZATION ──────────────────────────────────────────────
            Header("HUMANIZATION", purple);

            ImGui.PushStyleColor(ImGuiCol.SliderGrab,       purple);
            ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, A(purple, 0.8f));
            ImGui.PushStyleColor(ImGuiCol.FrameBg,          purpleD);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered,   A(purple, 0.28f));
            Row("Cursor Steps", "smoothness", () => { int v = Settings.CursorSteps.Value;       if (ImGui.SliderInt("##steps", ref v, 2, 20)) Settings.CursorSteps.Value       = v; });
            Row("Step Delay",   "ms",         () => { int v = Settings.CursorStepDelayMs.Value; if (ImGui.SliderInt("##sdly",  ref v, 1, 15)) Settings.CursorStepDelayMs.Value = v; });
            ImGui.PopStyleColor(4);
            ImGui.Spacing();

            // ── OPTIONS ───────────────────────────────────────────────────
            Header("OPTIONS", green);

            bool mc = Settings.MoveCursor.Value;
            Toggle("Keep Cursor at Target", "— stays after click",  ref mc,  green);
            Settings.MoveCursor.Value = mc;

            bool dbg = Settings.ShowDebugOverlay.Value;
            Toggle("Debug Overlay", "— show aim crosshair", ref dbg, green);
            Settings.ShowDebugOverlay.Value = dbg;

            // ── Footer ────────────────────────────────────────────────────
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            ImGui.PushStyleColor(ImGuiCol.Text, muted);
            ImGui.SetCursorPosX((W - 200) / 2f);
            ImGui.Text("WASD Movement  \u2022  ExileCore Plugin");
            ImGui.PopStyleColor();
        }

        // ── Render ────────────────────────────────────────────────────────
        public override void Render()
        {
            if (!Settings.Enable.Value || !Settings.ShowDebugOverlay.Value) return;
            if (!GameController.Game.IngameState.InGame) return;
            bool w = IsKeyDown(Settings.KeyForward.Value),  a = IsKeyDown(Settings.KeyLeft.Value),
                 s = IsKeyDown(Settings.KeyBackward.Value), d = IsKeyDown(Settings.KeyRight.Value);
            if (!(w || a || s || d)) return;
            var t = GetScreenTarget(w, a, s, d);
            if (t == Vector2.Zero) return;
            var sp = new NVec2(t.X, t.Y);
            Graphics.DrawCircle(sp, 6f, Color.LimeGreen, 12, 2);
            Graphics.DrawLine(new NVec2(sp.X - 8, sp.Y), new NVec2(sp.X + 8, sp.Y), 1.5f, Color.LimeGreen);
            Graphics.DrawLine(new NVec2(sp.X, sp.Y - 8), new NVec2(sp.X, sp.Y + 8), 1.5f, Color.LimeGreen);
        }
    }
}