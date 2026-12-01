using System.Text.RegularExpressions;

/// <summary>
/// Accepts equivalent, small C++ entry points matching the actual battleship-sfml
/// src/main.cpp: include GameManager, create a manager, and run it.
/// This deliberately does not pretend to compile arbitrary C++.
/// </summary>
public static class BattleshipEntryPointValidator
{
    private static readonly Regex BlockComments = new Regex(@"/\*[\s\S]*?\*/", RegexOptions.Compiled);
    private static readonly Regex LineComments = new Regex(@"//[^\r\n]*", RegexOptions.Compiled);

    private static readonly Regex EntryPoint = new Regex(
        @"\A\s*\#\s*include\s*""GameManager\.h""\s*
          int\s+main\s*\(\s*(?:void\s*)?\)\s*\{\s*
          (?:
            GameManager\s+(?<object>[A-Za-z_]\w*)\s*(?:\(\s*\)|\{\s*\})?\s*;
            |
            GameManager\s+(?<object>[A-Za-z_]\w*)\s*=\s*GameManager\s*\{\s*\}\s*;
            |
            auto\s+(?<object>[A-Za-z_]\w*)\s*=\s*GameManager\s*\{\s*\}\s*;
          )
          \s*\k<object>\s*\.\s*run\s*\(\s*\)\s*;\s*
          (?:return\s+0\s*;\s*)?
          \}\s*\z",
        RegexOptions.Compiled | RegexOptions.IgnorePatternWhitespace);

    public static bool IsValid(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;
        string withoutComments = LineComments.Replace(BlockComments.Replace(code, " "), "");
        return EntryPoint.IsMatch(withoutComments);
    }
}
