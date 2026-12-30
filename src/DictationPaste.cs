using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private void KeepDictationFocus(Button button)
        {
            voiceTrigger = button;
            // WM_MOUSEACTIVATE protects the foreground window, but WPF also
            // tries to take keyboard focus on button down. Keep Tab working when active.
            button.SetBinding(FocusableProperty, new Binding("IsActive") { Source = this });
        }

        private async Task PasteDictation(IntPtr target, uint sequence)
        {
            if (target == IntPtr.Zero || sequence == 0 || quitting || dialogDepth > 0) return;
            // A fast local recognizer can finish before Ctrl+Alt+D is released.
            for (int i = 0; i < 20 && Platform.ModifiersDown(); i++) await Task.Delay(25);
            if (quitting || dialogDepth > 0 || Platform.ActiveWindow() != target || Platform.ModifiersDown() ||
                sequence != Platform.GetClipboardSequenceNumber()) return;

            if (target == handle)
            {
                var editor = Keyboard.FocusedElement as TextBox;
                if (editor != null && editor.IsKeyboardFocused && editor.IsEnabled && !editor.IsReadOnly)
                {
                    try { editor.Paste(); }
                    catch (ExternalException) { } // Another app opened the clipboard.
                }
                return;
            }

            // A stalled accessibility provider must never block the UI or paste later.
            var probe = Task.Run(() => Platform.FocusedEditor(target));
            if (await Task.WhenAny(probe, Task.Delay(1200)) != probe || !await probe) return;
            if (!quitting && dialogDepth == 0) Platform.PasteClipboard(target, sequence);
        }
    }

    internal static partial class Platform
    {
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

        internal static bool ModifiersDown()
        {
            return GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(0x11) < 0 ||
                GetAsyncKeyState(0x12) < 0 || GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0;
        }

        internal static bool FocusedEditor(IntPtr target)
        {
            try
            {
                if (target == IntPtr.Zero || GetForegroundWindow() != target) return false;
                var field = AutomationElement.FocusedElement;
                return EditableField(field) && field.Current.HasKeyboardFocus && GetForegroundWindow() == target;
            }
            catch (Exception) { return false; } // Closed window or unavailable provider. Keep the clipboard copy.
        }

        internal static bool EditableField(AutomationElement field)
        {
            if (field == null || field.Current.IsPassword || !field.Current.IsEnabled) return false;
            var type = field.Current.ControlType;
            if (type != ControlType.Edit && type != ControlType.Document) return false;

            object pattern;
            if (field.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                return !((ValuePattern)pattern).Current.IsReadOnly;
            if (!field.TryGetCurrentPattern(TextPattern.Pattern, out pattern)) return false;
            var selection = ((TextPattern)pattern).GetSelection();
            return selection.Length == 1 &&
                Equals(selection[0].GetAttributeValue(TextPattern.IsReadOnlyAttribute), false);
        }

        internal static void PasteClipboard(IntPtr target, uint sequence)
        {
            var keys = new[]
            {
                new KeyInput { Type = 1, Virtual = 0x11 },
                new KeyInput { Type = 1, Virtual = 0x56 },
                new KeyInput { Type = 1, Virtual = 0x56, Flags = 2 },
                new KeyInput { Type = 1, Virtual = 0x11, Flags = 2 }
            };
            if (!ModifiersDown() && GetClipboardSequenceNumber() == sequence && GetForegroundWindow() == target)
                SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(KeyInput)));
        }
    }
}
