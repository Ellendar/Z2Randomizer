using System.Linq;

namespace Z2Randomizer.RandomizerCore;

internal static class VanillaRom
{
    internal const int HeaderSize = 0x10;
    internal const int PrgSize = 0x20000;
    internal const int ChrSize = 0x20000;
    internal const int ChrOffset = HeaderSize + PrgSize;
    internal const int Size = ChrOffset + ChrSize;

    /// <summary>Validates an unmodified US ROM and normalizes its iNES header.</summary>
    internal static void Validate(ref byte[] data)
    {
        byte[] header = [0x4e, 0x45, 0x53, 0x1a, 0x08, 0x10, 0x12, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        byte[] expectedHash = [0x76, 0x4D, 0x36, 0xFA, 0x8A, 0x24, 0x50, 0x83, 0x4D, 0xA5, 0xE8, 0x19, 0x42, 0x81, 0x03, 0x5A];
        if (data.Length == Size - HeaderSize)
        {
            data = [.. header, .. data];
        }
        else if (data.Length == Size)
        {
            // ROM expansion replaces this header again.
            header.CopyTo(data, 0);
        }
        else
        {
            throw new UserFacingException("Invalid ROM size", "Please provide an unmodified Zelda 2 ROM (US release) with or without header.");
        }
        if (!expectedHash.SequenceEqual(MD5Hash.ComputeHash(data)))
        {
            throw new UserFacingException("Vanilla ROM checksum failure", "Please provide an unmodified Zelda 2 ROM (US release).");
        }
    }
}
