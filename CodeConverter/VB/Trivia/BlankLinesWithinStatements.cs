namespace ICSharpCode.CodeConverter.VB.Trivia;

/// <summary>
/// A blank line ends a VB logical line, even after an implicit line continuation: after an attribute (BC32035),
/// between the items of an initializer or the arguments of a call (BC30201). C# allows blank lines anywhere,
/// and the line trivia mapper copies them to the first token of the matching target line.
/// </summary>
internal static class BlankLinesWithinStatements
{
    public static SyntaxNode Remove(SyntaxNode root)
    {
        var tokensAfterBlankLines = root.DescendantTokens().Where(t => HasBlankLineBefore(t) && !StartsStatement(t));
        return root.ReplaceTokens(tokensAfterBlankLines, (original, rewritten) =>
            rewritten.WithLeadingTrivia(WithoutBlankLines(original.LeadingTrivia, keepOneLineBreak: !EndsLine(original.GetPreviousToken()))));
    }

    private static bool HasBlankLineBefore(SyntaxToken token)
    {
        int lineBreaks = token.LeadingTrivia.Count(t => t.IsEndOfLine());
        return lineBreaks > 0 && lineBreaks > (EndsLine(token.GetPreviousToken()) ? 0 : 1);
    }

    /// <remarks>
    /// A lambda header and the statement of a single-line lambda are statements in the syntax tree, but not lines of their own.
    /// </remarks>
    private static bool StartsStatement(SyntaxToken token)
    {
        var statement = token.Parent?.AncestorsAndSelf().OfType<VBSyntax.StatementSyntax>()
            .FirstOrDefault(s => s is not VBSyntax.LambdaHeaderSyntax && s.Parent is not VBSyntax.SingleLineLambdaExpressionSyntax);
        return statement == null || statement.GetFirstToken() == token;
    }

    private static bool EndsLine(SyntaxToken token) => token == default || token.TrailingTrivia.Any(t => t.IsEndOfLine());

    /// <summary>
    /// Removes lines that contain only whitespace. If the previous token doesn't end its line, the first of them is the line break, which is kept.
    /// </summary>
    private static IEnumerable<SyntaxTrivia> WithoutBlankLines(SyntaxTriviaList trivia, bool keepOneLineBreak)
    {
        var currentLine = new List<SyntaxTrivia>();
        foreach (var t in trivia) {
            currentLine.Add(t);
            if (!t.IsEndOfLine()) continue;
            if (!currentLine.All(x => x.IsWhitespaceOrEndOfLine())) {
                foreach (var kept in currentLine) yield return kept;
                keepOneLineBreak = false;
            } else if (keepOneLineBreak) {
                yield return t;
                keepOneLineBreak = false;
            }
            currentLine.Clear();
        }
        foreach (var kept in currentLine) yield return kept;
    }
}
