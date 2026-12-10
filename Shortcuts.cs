using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Input;

namespace SeriPen
{
    internal enum ShortcutAction { Drawing, Wheel, Pen, Highlighter, Eraser, Undo, Clear, Redo }

    internal struct ShortcutBinding
    {
        internal const uint Alt = 1, Control = 2, Shift = 4, Windows = 8;
        internal readonly uint Modifiers, Key;

        internal static readonly string[] ActionNames =
            { "Toggle drawing", "Quick wheel", "Pen", "Highlighter", "Eraser", "Undo ink", "Clear all", "Redo ink" };
        internal static readonly uint[] ModifierChoices =
            { 0, Control, Alt, Shift, Windows, Control | Alt, Control | Shift, Alt | Shift,
                Control | Alt | Shift, Windows | Control, Windows | Alt, Windows | Shift,
                Windows | Control | Alt, Windows | Control | Shift, Windows | Alt | Shift,
                Windows | Control | Alt | Shift };
        internal static readonly uint[] KeyChoices = BuildKeys();
        private static readonly ShortcutBinding[] Defaults =
        {
            new ShortcutBinding(Control | Alt, 0x50), new ShortcutBinding(Control | Alt, 0x57),
            new ShortcutBinding(Control | Alt, 0x31), new ShortcutBinding(Control | Alt, 0x32),
            new ShortcutBinding(Control | Alt, 0x33), new ShortcutBinding(Control, 0x5A),
            new ShortcutBinding(Control | Alt, 0x58), new ShortcutBinding(Control | Shift, 0x5A)
        };

        internal ShortcutBinding(uint modifiers, uint key)
        {
            Modifiers = modifiers;
            Key = modifiers == 0 ? 0 : key;
        }

        internal bool Enabled { get { return Key != 0; } }

        internal static ShortcutBinding Default(ShortcutAction action) { return Defaults[(int)action]; }
        internal bool Matches(ShortcutBinding other) { return Key == other.Key && Modifiers == other.Modifiers; }

        internal static string ModifierLabel(uint modifiers)
        {
            var names = new List<string>();
            if ((modifiers & Control) != 0) names.Add("Ctrl");
            if ((modifiers & Alt) != 0) names.Add("Alt");
            if ((modifiers & Shift) != 0) names.Add("Shift");
            if ((modifiers & Windows) != 0) names.Add("Win");
            return names.Count == 0 ? "Disabled" : string.Join(" + ", names);
        }

        internal static string KeyLabel(uint key)
        {
            if (key >= 0x30 && key <= 0x39) return ((char)key).ToString();
            return KeyInterop.KeyFromVirtualKey((int)key).ToString();
        }

        public override string ToString()
        {
            return Enabled ? ModifierLabel(Modifiers) + " + " + KeyLabel(Key) : "Disabled";
        }

        internal string Serialize()
        {
            return Modifiers.ToString(CultureInfo.InvariantCulture) + "," + Key.ToString(CultureInfo.InvariantCulture);
        }

        internal static bool TryParse(string value, out ShortcutBinding binding)
        {
            binding = default(ShortcutBinding);
            string[] parts = value.Split(',');
            uint modifiers, key;
            if (parts.Length != 2 || !uint.TryParse(parts[0], out modifiers) || !uint.TryParse(parts[1], out key) ||
                modifiers > 15 || (modifiers == 0 ? key != 0 : Array.IndexOf(KeyChoices, key) < 0)) return false;
            binding = new ShortcutBinding(modifiers, key);
            return true;
        }

        private static uint[] BuildKeys()
        {
            var keys = new List<uint>();
            for (uint key = 0x41; key <= 0x5A; key++) keys.Add(key);
            for (uint key = 0x30; key <= 0x39; key++) keys.Add(key);
            for (uint key = 0x70; key <= 0x7A; key++) keys.Add(key);
            for (uint key = 0x7C; key <= 0x87; key++) keys.Add(key);
            keys.AddRange(new uint[] { 0x20, 0x08, 0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28 });
            return keys.ToArray();
        }
    }
}
