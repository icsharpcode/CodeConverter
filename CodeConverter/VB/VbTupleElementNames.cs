namespace ICSharpCode.CodeConverter.VB;

internal static class VbTupleElementNames
{
    /// <summary>
    /// VB checks tuple element names ignoring case (BC37260-BC37262,
    /// https://learn.microsoft.com/en-us/dotnet/visual-basic/programming-guide/language-features/data-types/tuples),
    /// so a name C# accepts only by its case is dropped: the element stays reachable as ItemN.
    /// </summary>
    public static bool IsValid(IReadOnlyList<string> names, int position)
    {
        var name = names[position];
        if (ReservedTupleElementNames.Contains(name)) return false;
        if (IsItemName(name, out var itemNumber)) return itemNumber == position + 1;
        return names.Count(n => CaseInsensitiveComparison.Equals(n, name)) == 1;
    }

    /// <returns>The ItemN name of a tuple element whose own name is dropped, null for any other field</returns>
    public static string ItemNameIfInvalid(IFieldSymbol field)
    {
        if (field.CorrespondingTupleField is not { } itemField || field.Name == itemField.Name) return null;
        var names = field.ContainingType.TupleElements.Select(e => e.Name).ToList();
        return IsValid(names, names.IndexOf(field.Name)) ? null : itemField.Name;
    }

    private static bool IsItemName(string name, out int itemNumber)
    {
        itemNumber = 0;
        var digits = name.Length > 4 && name.StartsWith("Item", StringComparison.OrdinalIgnoreCase) ? name.Substring(4) : "";
        return digits.Length is > 0 and < 10 && digits[0] != '0' && digits.All(char.IsDigit) && int.TryParse(digits, out itemNumber);
    }

    private static readonly HashSet<string> ReservedTupleElementNames = new(
        new[] { "CompareTo", "Deconstruct", "Equals", "GetHashCode", "Rest", "ToString" }, CaseInsensitiveComparison.Comparer);
}
