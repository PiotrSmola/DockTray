namespace DockTray.Core.Settings;

[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>Skrót globalny zapisywany w ustawieniach jako tekst, np. <c>Win+Shift+D</c>.</summary>
/// <param name="Key">Litera, cyfra albo F1–F24.</param>
public sealed record HotkeyGesture(HotkeyModifiers Modifiers, string Key)
{
    public IReadOnlyList<string> Parts
    {
        get
        {
            var parts = new List<string>(4);
            if (Modifiers.HasFlag(HotkeyModifiers.Win))
            {
                parts.Add("Win");
            }

            if (Modifiers.HasFlag(HotkeyModifiers.Control))
            {
                parts.Add("Ctrl");
            }

            if (Modifiers.HasFlag(HotkeyModifiers.Alt))
            {
                parts.Add("Alt");
            }

            if (Modifiers.HasFlag(HotkeyModifiers.Shift))
            {
                parts.Add("Shift");
            }

            parts.Add(Key);
            return parts;
        }
    }

    /// <summary>Kod klawisza wirtualnego Windows (VK_*).</summary>
    public int VirtualKey => Key.Length == 1 ? Key[0] : 0x6F + int.Parse(Key.AsSpan(1));

    public static HotkeyGesture? Parse(string? text)
    {
        var modifiers = HotkeyModifiers.None;
        string? key = null;

        foreach (var part in (text ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (part.ToUpperInvariant())
            {
                case "WIN":
                    modifiers |= HotkeyModifiers.Win;
                    break;
                case "CTRL" or "CONTROL":
                    modifiers |= HotkeyModifiers.Control;
                    break;
                case "ALT":
                    modifiers |= HotkeyModifiers.Alt;
                    break;
                case "SHIFT":
                    modifiers |= HotkeyModifiers.Shift;
                    break;
                case var candidate when key is null && IsValidKey(candidate):
                    key = candidate;
                    break;
                default:
                    return null;
            }
        }

        // Sam Shift+litera przechwyciłby zwykłe pisanie wielkich liter.
        return key is not null && (modifiers & ~HotkeyModifiers.Shift) != 0 ? new HotkeyGesture(modifiers, key) : null;
    }

    public override string ToString() => string.Join('+', Parts);

    private static bool IsValidKey(string key) =>
        (key.Length == 1 && key[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9') && key.Length == 1)
        || (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key.AsSpan(1), out var number) && number is >= 1 and <= 24 && key[1] != '0');
}
