using System.Runtime.InteropServices;

namespace ROInput;

// Included in both RO and the standalone viewer. VK_CONTROL covers left and
// right Ctrl regardless of the game's keyboard layout or crouch binding.
internal static class ShortcutKeys
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    internal static bool Held(int key) => key != 0 && (GetAsyncKeyState(key) & 0x8000) != 0;
    internal static bool Ctrl => Held(0x11);
    internal static bool Alt => Held(0x12);
    internal static bool ViewerModifiers => Ctrl && Alt;
    internal static bool DamageModifiers => Ctrl && !Alt;
    // Never treat the release of a chord as a single Ctrl tap. The viewer's
    // final keys are configurable, so reserve its entire Ctrl+Alt prefix.
    internal static bool OtherCommandHeld => Alt || Held(0x49) || Held(0x70) || Held(0x71) || Held(0x4D);
}
