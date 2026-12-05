using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

public sealed class FlowchartGroupMapTests
{
    [Fact]
    public void Read_WithoutGroups_ReturnsValidEmptyMapAndRootScopes_INV102()
    {
        const string source = "flowchart LR\nsubgraphing\nendless\nA --> B";
        var map = FlowchartGroupMap.Read(source);

        map.IsValid.ShouldBeTrue();
        map.Groups.ShouldBeEmpty();
        map.CloseOrder.ShouldBeEmpty();
        FlowchartGroup.Root.ShouldBe(-1);
        map.ScopeOf(source.IndexOf("A --> B", StringComparison.Ordinal)).ShouldBe(FlowchartGroup.Root);
    }

    [Theory]
    [InlineData("subgraph id [Title]", "id", "Title")]
    [InlineData("subgraph id[\"Добыча\"]", "id", "Добыча")]
    [InlineData("subgraph Участок [ДоБыЧа Ёжик]", "Участок", "ДоБыЧа Ёжик")]
    [InlineData("subgraph Подготовка", "Подготовка", "Подготовка")]
    [InlineData("subgraph Добыча и Подготовка", null, "Добыча и Подготовка")]
    [InlineData("subgraph \"Добыча #quot; Ёжик\"", null, "Добыча \" Ёжик")]
    [InlineData("subgraph id[\"Добыча #49;\"]", "id", "Добыча 1")]
    [InlineData("subgraph", null, "Группа")]
    public void Read_GroupHeader_PreservesDisplayedTitleAndMermaidIdentity_INV102(
        string header,
        string? expectedId,
        string expectedTitle)
    {
        var map = FlowchartGroupMap.Read($"flowchart TB\n{header}\nend");

        map.IsValid.ShouldBeTrue();
        var group = map.Groups.Single();
        group.MermaidId.ShouldBe(expectedId);
        group.Title.ShouldBe(expectedTitle);
        group.Index.ShouldBe(0);
        group.ParentIndex.ShouldBe(FlowchartGroup.Root);
    }

    [Fact]
    public void Read_NestedAndEmptyGroups_IndexesPreorderScopesAndMatchedSpans_INV102()
    {
        const string source = "flowchart LR\r\nsubgraph outer [Цех]\r\n A[Ёжик]\r\n subgraph inner [Цех]\r\n end\r\n B[Нефть]\r\nend\r\nC[Контроль]\r\n";
        var map = FlowchartGroupMap.Read(source);

        map.IsValid.ShouldBeTrue();
        map.Groups.Select(g => g.Index).ShouldBe([0, 1]);
        map.Groups.Select(g => g.ParentIndex).ShouldBe([FlowchartGroup.Root, 0]);
        map.Groups.Select(g => g.Title).ShouldBe(["Цех", "Цех"]);
        map.Groups.Select(g => g.MermaidId).ShouldBe(["outer", "inner"]);
        map.CloseOrder.ShouldBe([1, 0]);

        map.OpenOf(0).Text.ShouldBe("subgraph outer [Цех]");
        map.OpenOf(0).Start.ShouldBe(source.IndexOf("subgraph outer", StringComparison.Ordinal));
        map.OpenOf(1).Text.ShouldBe("subgraph inner [Цех]");
        map.EndOf(0).ShouldNotBeNull().Start.ShouldBe(source.LastIndexOf("end", StringComparison.Ordinal));
        map.EndOf(1).ShouldNotBeNull().Start.ShouldBe(source.IndexOf(" end", StringComparison.Ordinal) + 1);
        map.ScopeOf(source.IndexOf("A[", StringComparison.Ordinal)).ShouldBe(0);
        map.ScopeOf(source.IndexOf("B[", StringComparison.Ordinal)).ShouldBe(0);
        map.ScopeOf(source.IndexOf("C[", StringComparison.Ordinal)).ShouldBe(FlowchartGroup.Root);
        map.ScopeOf(source.Length + 10).ShouldBe(FlowchartGroup.Root);
    }

    [Fact]
    public void Read_SemicolonsCommentsAndFrontMatter_ReusesStatementOffsets_INV102()
    {
        const string source = "---\ntitle: Добыча\n---\n%% до\nflowchart LR; subgraph one [Один]; A[Ёжик]; %% внутри\nsubgraph two; end; end; B[Конец]";
        var map = FlowchartGroupMap.Read(source);
        var fromStatements = FlowchartGroupMap.Read(FlowchartStatements.Read(source));

        map.IsValid.ShouldBeTrue();
        map.Groups.Select(g => g.Title).ShouldBe(["Один", "two"]);
        map.CloseOrder.ShouldBe([1, 0]);
        map.ScopeOf(source.IndexOf("A[", StringComparison.Ordinal)).ShouldBe(0);
        map.ScopeOf(source.IndexOf("B[", StringComparison.Ordinal)).ShouldBe(FlowchartGroup.Root);
        fromStatements.Groups.ShouldBe(map.Groups);
        fromStatements.CloseOrder.ShouldBe(map.CloseOrder);
        fromStatements.IsValid.ShouldBe(map.IsValid);
        fromStatements.ScopeOf(source.IndexOf("A[", StringComparison.Ordinal)).ShouldBe(0);
    }

    [Theory]
    [InlineData("flowchart LR\nend")]
    [InlineData("flowchart LR\nsubgraph g\nA[Ёжик]")]
    [InlineData("flowchart LR\nsubgraph same [Один]\nend\nsubgraph same [Два]\nend")]
    public void Read_UnbalancedOrDuplicateExplicitIds_IsInvalid_INV102(string source)
    {
        FlowchartGroupMap.Read(source).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Read_UnclosedGroup_RetainsOpeningWithoutInventingClosing_INV102()
    {
        const string source = "flowchart LR\nsubgraph g [Цех]\nA[Ёжик]";
        var map = FlowchartGroupMap.Read(source);

        map.Groups.Single().Index.ShouldBe(0);
        map.OpenOf(0).Text.ShouldBe("subgraph g [Цех]");
        map.EndOf(0).ShouldBeNull();
        map.CloseOrder.ShouldBeEmpty();
        map.ScopeOf(source.IndexOf("A[", StringComparison.Ordinal)).ShouldBe(0);
    }

    [Fact]
    public void Read_DuplicateTitlesAndDifferentlyCasedIds_RemainValidAndDistinct_INV102()
    {
        const string source = "flowchart LR\nsubgraph first [Цех]\nend\nsubgraph second [Цех]\nend\nsubgraph ID\nend\nsubgraph id\nend";
        var map = FlowchartGroupMap.Read(source);

        map.IsValid.ShouldBeTrue();
        map.Groups.Select(g => g.Index).ShouldBe([0, 1, 2, 3]);
        map.Groups.Select(g => g.Title).ShouldBe(["Цех", "Цех", "ID", "id"]);
        map.Groups.Select(g => g.MermaidId).ShouldBe(["first", "second", "ID", "id"]);
        map.CloseOrder.ShouldBe([0, 1, 2, 3]);
    }
}
