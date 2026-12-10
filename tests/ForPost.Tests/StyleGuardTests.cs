using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ForPost.Tests;

/// <summary>
/// Every method fits on one screen: no line wider than 80 characters,
/// no method, constructor, accessor or local function longer than 20 lines.
/// </summary>
public class StyleGuardTests
{
    private const int MaxLineWidth = 80;
    private const int MaxMethodLines = 20;

    [Fact]
    public void No_line_is_wider_than_the_screen() =>
        Assert.Empty(SourceFiles().SelectMany(WideLines));

    [Fact]
    public void No_method_is_taller_than_the_screen() =>
        Assert.Empty(SourceFiles().SelectMany(LongMethods));

    private static IEnumerable<string> WideLines(string path) =>
        File.ReadAllLines(path)
            .Select((line, index) => (line, index))
            .Where(item => item.line.Length > MaxLineWidth)
            .Select(item => $"{Relative(path)}:{item.index + 1} "
                + $"({item.line.Length} chars)");

    private static IEnumerable<string> LongMethods(string path)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path));
        return tree.GetRoot().DescendantNodes()
            .Where(IsMethodLike)
            .Select(node => (node, lines: LineCount(node)))
            .Where(item => item.lines > MaxMethodLines)
            .Select(item => $"{Relative(path)}:{StartLine(item.node)} "
                + $"{Name(item.node)} ({item.lines} lines)");
    }

    private static bool IsMethodLike(SyntaxNode node) =>
        node is BaseMethodDeclarationSyntax
            or AccessorDeclarationSyntax
            or LocalFunctionStatementSyntax;

    private static int LineCount(SyntaxNode node)
    {
        var tree = node.SyntaxTree;
        var start = tree.GetLineSpan(new(CodeStart(node), 0));
        var end = node.GetLocation().GetLineSpan();
        return end.EndLinePosition.Line - start.StartLinePosition.Line + 1;
    }

    /// <summary>
    /// Attributes such as [InlineData] are test data, not code: the method
    /// is measured from its first modifier or signature token.
    /// </summary>
    private static int CodeStart(SyntaxNode node) =>
        node is MemberDeclarationSyntax { AttributeLists.Count: > 0 } member
            ? AfterAttributes(member)
            : node.SpanStart;

    private static int AfterAttributes(MemberDeclarationSyntax member) =>
        member.AttributeLists.Last().GetLastToken().GetNextToken().SpanStart;

    private static int StartLine(SyntaxNode node) =>
        node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    private static string Name(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.Text,
        ConstructorDeclarationSyntax ctor => ctor.Identifier.Text,
        LocalFunctionStatementSyntax local => local.Identifier.Text,
        _ => node.Kind().ToString(),
    };

    private static IEnumerable<string> SourceFiles() =>
        Directory
            .EnumerateFiles(RepoRoot(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path));

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar) is var parts
        && (parts.Contains("bin") || parts.Contains("obj"));

    private static string Relative(string path) =>
        Path.GetRelativePath(RepoRoot(), path);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !IsRepoRoot(dir))
            dir = dir.Parent;
        return dir?.FullName
            ?? throw new InvalidOperationException("ForPost.slnx not found");
    }

    private static bool IsRepoRoot(DirectoryInfo dir) =>
        File.Exists(Path.Combine(dir.FullName, "ForPost.slnx"));
}
