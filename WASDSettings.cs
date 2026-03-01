using System.Windows.Forms;
using ExileCore.Shared.Attributes;
using ExileCore.Shared.Interfaces;
using ExileCore.Shared.Nodes;

namespace WASD
{
    public class WASDSettings : ISettings
    {
        public ToggleNode Enable { get; set; } = new ToggleNode(true);

        // ── Key Bindings ──────────────────────────────────────────────────
        [Menu("Forward Key", "Key to move forward / north")]
        public HotkeyNode KeyForward { get; set; } = new HotkeyNode(Keys.W);

        [Menu("Left Key", "Key to move left / west")]
        public HotkeyNode KeyLeft { get; set; } = new HotkeyNode(Keys.A);

        [Menu("Backward Key", "Key to move backward / south")]
        public HotkeyNode KeyBackward { get; set; } = new HotkeyNode(Keys.S);

        [Menu("Right Key", "Key to move right / east")]
        public HotkeyNode KeyRight { get; set; } = new HotkeyNode(Keys.D);

        // ── Movement Tuning ───────────────────────────────────────────────
        [Menu("Move Distance", "How far ahead to click in screen pixels. 150-250 is a good range.")]
        public RangeNode<int> MoveDistance { get; set; } = new RangeNode<int>(180, 50, 600);

        [Menu("Move Interval (ms)", "How often to re-send the move command while a key is held.")]
        public RangeNode<int> MoveIntervalMs { get; set; } = new RangeNode<int>(100, 100, 300);

        // ── Mouse Button ──────────────────────────────────────────────────
        [Menu("Move Mouse Button", "Which mouse button triggers movement. LeftClick if you use Move Only on LMB.")]
        public ListNode MoveButton { get; set; } = new ListNode { Value = "RightClick", Values = new System.Collections.Generic.List<string> { "RightClick", "LeftClick" } };

        // ── Humanization ─────────────────────────────────────────────────
        [Menu("Cursor Steps", "How many intermediate steps to use when smoothly moving the cursor. Higher = smoother but slightly more CPU.")]
        public RangeNode<int> CursorSteps { get; set; } = new RangeNode<int>(8, 2, 20);

        [Menu("Cursor Step Delay (ms)", "Delay in milliseconds between each cursor step. Controls how fast the cursor glides.")]
        public RangeNode<int> CursorStepDelayMs { get; set; } = new RangeNode<int>(3, 1, 15);

        // ── Cursor Behaviour ──────────────────────────────────────────────
        [Menu("Move Cursor Visually", "If ON, cursor stays at the movement target after moving. If OFF, cursor returns to original position.")]
        public ToggleNode MoveCursor { get; set; } = new ToggleNode(false);

        // ── Debug ─────────────────────────────────────────────────────────
        [Menu("Show Debug Overlay", "Draw a crosshair at the movement target point while WASD keys are held.")]
        public ToggleNode ShowDebugOverlay { get; set; } = new ToggleNode(false);
    }
}
