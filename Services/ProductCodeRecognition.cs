using System.Text.RegularExpressions;

namespace BlazorStoc.Services;

// A code read from an invoice often carries the value of a parameter at its end ("DS-2CD1021-I-2.8mm", "DS-2CD1021-I 2,8mm"). Against the parameters defined for the
// subcategory the tail is split: the rest is the model and the tail the value, which the product form preselects. A value is recognised only if it is in the list
// of its parameter (nothing is invented); the separator before it is a space, a dash, an underscore or a slash, the decimal comma equals the point, and the unit
// may be glued to the number or not. Several values are taken from the end backwards, one per slot (a family gives one of its members).
public sealed record RecognizedValue(SubcategoryParameter Parameter, ParameterListValue Value, string Text);
public sealed record CodeRecognition(string Model, IReadOnlyList<RecognizedValue> Values)
{
    public bool Found => Values.Count > 0;
}

public static class ProductCodeRecognition
{
    private const string Separators = @"[\s\-_/]";

    public static CodeRecognition Recognize(string code, IReadOnlyList<ParameterSlot> slots)
    {
        var model = (code ?? "").Trim();
        var found = new List<RecognizedValue>();
        var usedSlots = new HashSet<int>();
        for (var round = 0; round < slots.Count && model.Length > 0; round++)
        {
            (ParameterSlot Slot, SubcategoryParameter Parameter, ParameterListValue Value, Match Match)? best = null;
            foreach (var (slot, index) in slots.Select((slot, index) => (slot, index)))
            {
                if (usedSlots.Contains(index)) continue;
                foreach (var parameter in slot.Members)
                    foreach (var value in parameter.Values)
                    {
                        var match = TailMatch(model, parameter, value);
                        if (match is null || match.Index == 0) continue;   // a value alone is not a code: a model must remain
                        if (best is null || match.Length > best.Value.Match.Length) best = (slot, parameter, value, match);
                    }
            }
            if (best is null) break;
            var (bestSlot, bestParameter, bestValue, bestMatch) = best.Value;
            found.Insert(0, new RecognizedValue(bestParameter, bestValue, bestMatch.Value.Trim(' ', '-', '_', '/')));
            usedSlots.Add(slots.ToList().IndexOf(bestSlot));
            model = model[..bestMatch.Index].TrimEnd(' ', '-', '_', '/', '\t');
        }
        return new CodeRecognition(model, found);
    }

    // The separator and the value (with or without its unit) at the very end of the code.
    private static Match? TailMatch(string code, SubcategoryParameter parameter, ParameterListValue value)
    {
        var shown = parameter.Unit.Length == 0 ? [value.Value] : new[] { parameter.Display(value.Value), value.Value };
        foreach (var text in shown.OrderByDescending(item => item.Length))
        {
            var pattern = Separators + "+" + Flexible(text, parameter.Unit) + @"\s*$";
            var match = Regex.Match(code, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success) return match;
        }
        return null;
    }

    // The decimal separator is either, spaces around the unit and inside the text are optional or any number.
    private static string Flexible(string text, string unit)
    {
        var parts = new List<string>();
        foreach (var ch in text)
        {
            if (ch == '.' || ch == ',') parts.Add("[.,]");
            else if (char.IsWhiteSpace(ch)) parts.Add(@"\s*");
            else parts.Add(Regex.Escape(ch.ToString()));
        }
        return string.Concat(parts);
    }
}

// Tags of the subcategory named in the text taken from the invoice ("Camera IP ... ColorVu" turns "ColorVu" On): whole words, no difference of case or diacritics.
public static class ProductTagRecognition
{
    public static IReadOnlyList<SubcategoryTag> Found(string? text, IEnumerable<SubcategoryTag> tags)
    {
        var haystack = Fold(text);
        if (haystack.Length == 0) return [];
        return tags.Where(tag =>
        {
            var name = Fold(tag.Name);
            if (name.Length == 0) return false;
            var pattern = @"(?<![\p{L}\p{N}])" + string.Join(@"\s+", name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape)) + @"(?![\p{L}\p{N}])";
            return Regex.IsMatch(haystack, pattern, RegexOptions.CultureInvariant);
        }).ToList();
    }

    private static string Fold(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var decomposed = value.Normalize(System.Text.NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark) builder.Append(char.ToLowerInvariant(ch));
        return builder.ToString().Normalize(System.Text.NormalizationForm.FormC).Trim();
    }
}
