namespace Clearlock.Core;

/// <summary>What's typed in the pill. Kept in one array that's wiped, never in a string,
/// since strings can't be erased from memory.</summary>
public sealed class PasswordBuffer
{
    public const int Capacity = 256;
    // Pinned so the garbage collector never leaves copies behind when it moves things.
    private readonly char[] characters = GC.AllocateArray<char>(Capacity + 1, pinned: true);
    public int Length { get; private set; }

    public bool Append(char c)
    {
        if (Length == Capacity || char.IsControl(c)) return false;
        characters[Length++] = c;
        return true;
    }

    public void Backspace()
    {
        if (Length == 0) return;
        // An emoji or other pair goes as one.
        if (Length > 1 && char.IsLowSurrogate(characters[Length - 1])) characters[--Length] = '\0';
        characters[--Length] = '\0';
    }

    public void Clear()
    {
        Array.Clear(characters);
        Length = 0;
    }

    /// <summary>A pinned, zero-terminated copy for checking. The caller wipes it.</summary>
    public char[] CopyForChecking()
    {
        var copy = GC.AllocateArray<char>(Length + 1, pinned: true);
        characters.AsSpan(0, Length).CopyTo(copy);
        return copy;
    }
}
