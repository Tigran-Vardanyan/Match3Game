using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Match3;

/// <summary>Tiny built-in 5x7 bitmap font, so the game needs no content files.</summary>
public static class PixelFont
{
    static readonly Dictionary<char, string> G = new()
    {
        ['A'] = "01110,10001,10001,11111,10001,10001,10001",
        ['B'] = "11110,10001,10001,11110,10001,10001,11110",
        ['C'] = "01110,10001,10000,10000,10000,10001,01110",
        ['D'] = "11110,10001,10001,10001,10001,10001,11110",
        ['E'] = "11111,10000,10000,11110,10000,10000,11111",
        ['F'] = "11111,10000,10000,11110,10000,10000,10000",
        ['G'] = "01110,10001,10000,10111,10001,10001,01111",
        ['H'] = "10001,10001,10001,11111,10001,10001,10001",
        ['I'] = "01110,00100,00100,00100,00100,00100,01110",
        ['K'] = "10001,10010,10100,11000,10100,10010,10001",
        ['L'] = "10000,10000,10000,10000,10000,10000,11111",
        ['M'] = "10001,11011,10101,10101,10001,10001,10001",
        ['N'] = "10001,11001,10101,10011,10001,10001,10001",
        ['O'] = "01110,10001,10001,10001,10001,10001,01110",
        ['P'] = "11110,10001,10001,11110,10000,10000,10000",
        ['R'] = "11110,10001,10001,11110,10100,10010,10001",
        ['S'] = "01111,10000,10000,01110,00001,00001,11110",
        ['T'] = "11111,00100,00100,00100,00100,00100,00100",
        ['U'] = "10001,10001,10001,10001,10001,10001,01110",
        ['V'] = "10001,10001,10001,10001,10001,01010,00100",
        ['Y'] = "10001,10001,01010,00100,00100,00100,00100",
        ['0'] = "01110,10001,10011,10101,11001,10001,01110",
        ['1'] = "00100,01100,00100,00100,00100,00100,01110",
        ['2'] = "01110,10001,00001,00010,00100,01000,11111",
        ['3'] = "11110,00001,00001,01110,00001,00001,11110",
        ['4'] = "00010,00110,01010,10010,11111,00010,00010",
        ['5'] = "11111,10000,11110,00001,00001,10001,01110",
        ['6'] = "00110,01000,10000,11110,10001,10001,01110",
        ['7'] = "11111,00001,00010,00100,01000,01000,01000",
        ['8'] = "01110,10001,10001,01110,10001,10001,01110",
        ['9'] = "01110,10001,10001,01111,00001,00010,01100",
        [':'] = "00000,00100,00000,00000,00100,00000,00000",
        ['-'] = "00000,00000,00000,11111,00000,00000,00000",
    };

    public static int Width(string s, int scale) => s.Length == 0 ? 0 : s.Length * 6 * scale - scale;

    public static void Draw(SpriteBatch sb, Texture2D px, string s, Vector2 pos, int scale, Color color, bool shadow = true)
    {
        if (shadow) DrawRaw(sb, px, s, pos + new Vector2(scale, scale), scale, new Color(0, 0, 0, 120));
        DrawRaw(sb, px, s, pos, scale, color);
    }

    public static void DrawCentered(SpriteBatch sb, Texture2D px, string s, Vector2 center, int scale, Color color)
    {
        var pos = new Vector2(center.X - Width(s, scale) / 2f, center.Y - 7 * scale / 2f);
        Draw(sb, px, s, pos, scale, color);
    }

    static void DrawRaw(SpriteBatch sb, Texture2D px, string s, Vector2 pos, int scale, Color color)
    {
        int x = (int)pos.X;
        foreach (char ch in s)
        {
            if (G.TryGetValue(char.ToUpperInvariant(ch), out var glyph))
            {
                var rows = glyph.Split(',');
                for (int r = 0; r < 7; r++)
                    for (int c = 0; c < 5; c++)
                        if (rows[r][c] == '1')
                            sb.Draw(px, new Rectangle(x + c * scale, (int)pos.Y + r * scale, scale, scale), color);
            }
            x += 6 * scale;
        }
    }
}
