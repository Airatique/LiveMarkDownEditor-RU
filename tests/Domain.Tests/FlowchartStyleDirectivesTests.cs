using System;
using System.Collections.Generic;
using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for <see cref="FlowchartStyleDirectives"/>, which keeps hand-authored Flowchart style
/// declarations attached to surviving Diagram Nodes and Diagram Edges (INV-101).
/// </summary>
public sealed class FlowchartStyleDirectivesTests
{
    private static readonly IReadOnlySet<string> NoRemovedIds = new HashSet<string>(StringComparer.Ordinal);
    private static readonly IReadOnlyList<int?> IdentityEdges = [0, 1, 2, 3];

    [Theory]
    [InlineData("classDef hot fill:#f00")]
    [InlineData("class A hot")]
    [InlineData("style A fill:red")]
    [InlineData("click A callback")]
    [InlineData("linkStyle default stroke:red")]
    [InlineData("linkStyle 0,2 stroke:red")]
    public void IsDirective_RecognizesStandaloneStyleDirectives_INV101(string statement)
    {
        FlowchartStyleDirectives.IsDirective(statement).ShouldBeTrue();
    }

    [Theory]
    [InlineData("classification A hot")]
    [InlineData("classDefinition hot fill:red")]
    [InlineData("styleGuide A fill:red")]
    [InlineData("linkStyles 0 stroke:red")]
    [InlineData("Class A hot")]
    [InlineData("direction LR")]
    [InlineData("%% class A hot")]
    public void IsDirective_RejectsUnknownStatementsAndKeywordLookalikes_INV101(string statement)
    {
        FlowchartStyleDirectives.IsDirective(statement).ShouldBeFalse();
    }

    [Fact]
    public void TryRewrite_ClassDefinition_IsPreservedVerbatim_INV101()
    {
        const string statement = "classDef  hot\tfill:#f00,stroke:#A0A0A0,content:\"A\\B\"";

        Unchanged(statement, Removed("hot"), [null]);
    }

    [Fact]
    public void TryRewrite_DefaultLinkStyle_IsPreservedVerbatim_INV101()
    {
        const string statement = "linkStyle  default\tstroke:red,stroke-width:2px";

        Unchanged(statement, Removed("A"), [null]);
    }

    [Theory]
    [InlineData("class AA,\tAAB hot")]
    [InlineData("style AA fill:red")]
    [InlineData("click AA call callback(\"A,AA\")")]
    [InlineData("style AA fill:red;content:\"A,AA\\B\"")]
    [InlineData("linkStyle 00, 02 stroke:#A0A0A0")]
    public void TryRewrite_UnaffectedDirective_ReturnsOriginalVerbatim_INV101(string statement)
    {
        Unchanged(statement, Removed("A"), IdentityEdges);
    }

    [Fact]
    public void TryRewrite_SharedClassList_RemovesOnlyTheDeletedNode_INV101()
    {
        Rewrite("class A,B,AA shared", Removed("A")).ShouldBe("class B,AA shared");
    }

    [Fact]
    public void TryRewrite_SharedClassList_PreservesSurvivingDelimitersAndPayload_INV101()
    {
        Rewrite("class A, B,\tAA shared", Removed("B")).ShouldBe("class A, AA shared");
    }

    [Fact]
    public void TryRewrite_ClassListDeletingLastTarget_LeavesNoTrailingDelimiter_INV101()
    {
        Rewrite("class A,\tB shared", Removed("B")).ShouldBe("class A shared");
    }

    [Fact]
    public void TryRewrite_ClassListWithEveryTargetRemoved_ReturnsEmpty_INV101()
    {
        Rewrite("class A,B shared", Removed("A", "B")).ShouldBeEmpty();
    }

    [Fact]
    public void TryRewrite_ClassList_MatchesIdsCaseSensitively_INV101()
    {
        Rewrite("class a,A shared", Removed("A")).ShouldBe("class a shared");
    }

    [Fact]
    public void TryRewrite_StyleWithDeletedNode_ReturnsEmpty_INV101()
    {
        Rewrite("style A fill:red,stroke:#fff", Removed("A")).ShouldBeEmpty();
    }

    [Fact]
    public void TryRewrite_ClickWithDeletedNode_ReturnsEmpty_INV101()
    {
        Rewrite("click A call callback(\"A\")", Removed("A")).ShouldBeEmpty();
    }

    [Fact]
    public void TryRewrite_LinkStyleList_RemapsOriginalEdgesAfterAnEarlierDeletion_INV101()
    {
        Rewrite(
                "linkStyle 0, 2,\t3 stroke:red,stroke-width:2px",
                NoRemovedIds,
                [null, 0, 1, 2])
            .ShouldBe("linkStyle 1,\t2 stroke:red,stroke-width:2px");
    }

    [Fact]
    public void TryRewrite_LinkStyleList_KeepsStylesOnTheirOriginalSurvivingEdges_INV101()
    {
        Rewrite("linkStyle 1,3 stroke:red", NoRemovedIds, [null, 0, 1, 2])
            .ShouldBe("linkStyle 0,2 stroke:red");
    }

    [Fact]
    public void TryRewrite_LinkStyleListDeletingLastTarget_LeavesNoTrailingDelimiter_INV101()
    {
        Rewrite("linkStyle 0,\t2 stroke:red", NoRemovedIds, [0, 1, null])
            .ShouldBe("linkStyle 0 stroke:red");
    }

    [Fact]
    public void TryRewrite_LinkStyleListWithEveryTargetRemoved_ReturnsEmpty_INV101()
    {
        Rewrite("linkStyle 0,1 stroke:red", NoRemovedIds, [null, null]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("class ,A hot")]
    [InlineData("class A,,B hot")]
    [InlineData("class A,")]
    [InlineData("style A,B fill:red")]
    [InlineData("click A,B callback")]
    [InlineData("class A\\,B hot")]
    [InlineData("style \"A\" fill:red")]
    public void TryRewrite_AmbiguousNodeTargetSyntax_ReturnsFalseAndOriginal_INV101(string statement)
    {
        Rejected(statement, Removed("A"), IdentityEdges);
    }

    [Theory]
    [InlineData("linkStyle 0,x stroke:red")]
    [InlineData("linkStyle -1 stroke:red")]
    [InlineData("linkStyle +1 stroke:red")]
    [InlineData("linkStyle 2147483648 stroke:red")]
    [InlineData("linkStyle 0,3 stroke:red")]
    [InlineData("linkStyle 0, stroke:red")]
    [InlineData("linkStyle default,0 stroke:red")]
    public void TryRewrite_MalformedOrUnknownEdgeTargets_ReturnsFalseAndOriginal_INV101(string statement)
    {
        Rejected(statement, NoRemovedIds, [0, 1, 2]);
    }

    [Fact]
    public void TryRewrite_UnknownStatement_ReturnsFalseAndOriginal_INV101()
    {
        Rejected("direction LR", Removed("A"), IdentityEdges);
    }

    private static IReadOnlySet<string> Removed(params string[] ids) =>
        new HashSet<string>(ids, StringComparer.Ordinal);

    private static string Rewrite(
        string statement,
        IReadOnlySet<string> removedIds,
        IReadOnlyList<int?>? edgeIndexes = null)
    {
        FlowchartStyleDirectives.TryRewrite(
            statement,
            removedIds,
            edgeIndexes ?? IdentityEdges,
            out var replacement).ShouldBeTrue();
        return replacement;
    }

    private static void Unchanged(
        string statement,
        IReadOnlySet<string> removedIds,
        IReadOnlyList<int?> edgeIndexes)
    {
        Rewrite(statement, removedIds, edgeIndexes).ShouldBe(statement);
    }

    private static void Rejected(
        string statement,
        IReadOnlySet<string> removedIds,
        IReadOnlyList<int?> edgeIndexes)
    {
        FlowchartStyleDirectives.TryRewrite(statement, removedIds, edgeIndexes, out var replacement)
            .ShouldBeFalse();
        replacement.ShouldBe(statement);
    }
}
