namespace Helm.Tools.NovelReader.Scraping;

/// <summary>
/// timotxt.com shows 149 common characters through a font of its own (family "bqg", /fonts/f24092.woff2): the page holds
/// Hangul syllables that the font draws as 的, 是, 人… This turns them back into the characters. The table was made on
/// 2026-12-30 by drawing every glyph of that font, matching it against the Chinese fonts of Windows and checking each one
/// by eye; three chapters of two books used only characters of the table. A page with another font is not decoded with
/// it (wrong text).
/// </summary>
public static class TimotxtText
{
    /// <summary>The name of the font file the table was made for.</summary>
    public const string FontId = "f24092";

    /// <summary>The code points the page holds, in order…</summary>
    private const string Codes = "괗굛굜궝귷그극깇깊꺅꺆꺗꺘꺛꺱꺲꺳꺴꺵꺶껗께껙껚껛껜껡껣껥껦껧껩꼆꼇꼊꼋꼌꼍꼎꼐꽗꽬꽭꽮꽱꾉꾊꾦꾨꾩꾫꾬꾭꾮꾿꿀꿁꿂꿗꿛꿢꿤꿦꿧꿨꿩꿫꿭꿮꿯꿰꿵꿷꿸꿹꿻뀐뀑뀔뀖뀗뀘뀙뀞뀟뀧뀪뀫뀬냪냫냬냭녈녉녊녌녍녠녡녢녤녦녧녨녪녿놀놂놅놆놇놊놋놌놖놘놙놚놛뇽뇾눁눂눃누눑눒눓눕늀늁늂늄늅늉늌늳늵덿뎀뎃돗땡땢땣땤떘떚";

    /// <summary>…and the character the font draws for each.</summary>
    private const string Chars = "二十丁七八人入九了刀力又三干土工才寸丈大上小口山巾千亡之已弓己也乞川么久勺丸凡及叉夫天元扎五支犬尤匹巨牙屯互切止少日中手午升仁片化仇仍斤爪反介父今凶乏氏欠丹勾六文方火心尺巴以允予幻玉末未打巧正功扔甘世古本可丙左石右布平的是在不有和我由只要他叫用四失生到代作地出就分乎令成句外冬包主市年它百同能而下子";

    private static readonly Dictionary<char, char> Map = Codes.Zip(Chars).ToDictionary(p => p.First, p => p.Second);

    public static bool IsTimotxt(Uri uri) => uri.Host.EndsWith("timotxt.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>The text holds Hangul syllables, which a Chinese novel page draws with a scrambling font.</summary>
    public static bool IsScrambled(string text) => text.Any(c => c is >= '\uAC00' and <= '\uD7A3');

    /// <summary>The text with the font's characters turned back into the real ones.</summary>
    public static string Decode(string text)
    {
        if (!IsScrambled(text)) return text;
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (Map.TryGetValue(chars[i], out var real)) chars[i] = real;
        return new string(chars);
    }

    /// <summary>The page draws its text with the font the table was made for (the font files it names or loaded).</summary>
    public static bool KnowsFont(string fonts) => fonts.Contains($"/fonts/{FontId}.", StringComparison.Ordinal);

    internal static int Length => Map.Count;
}
