using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

public sealed class FlowchartMembershipTests
{
    private const string Nested = "flowchart LR\r\nsubgraph plant [Завод]\r\n  subgraph old [Цех]\r\n    %% контроль\r\n    A[\"Ёжик\"]:::oil e1@-->|поток| B[Нефть]\r\n    linkStyle 0 stroke:red\r\n  end\r\n  subgraph next [Цех]\r\n    direction TB\r\n  end\r\nend\r\nB --> C\r\nclassDef oil fill:#ffc\r\n";

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-1)]
    public void ConnectedNodeMovesWithoutMovingItsNeighboursOrChangingEdgeOrdinals(int destination)
    {
        var original = FlowchartMembership.Read(Nested);
        original.GroupOf("A").ShouldBe(1);
        original.TryApply([], new Dictionary<string, int> { ["A"] = destination }, out var result).ShouldBeTrue();
        var reopened = FlowchartMembership.Read(result);
        reopened.GroupOf("A").ShouldBe(destination);
        reopened.GroupOf("B").ShouldBe(1);
        reopened.GroupOf("C").ShouldBe(-1);
        result.ShouldContain("%% контроль");
        result.ShouldContain("A[\"Ёжик\"]:::oil e1@-->|поток| B[Нефть]");
        result.IndexOf("e1@", StringComparison.Ordinal).ShouldBeLessThan(result.IndexOf("B --> C", StringComparison.Ordinal));
        result.ShouldContain("linkStyle 0 stroke:red");
        result.ShouldContain("classDef oil fill:#ffc");
        result.Replace("\r\n", "").ShouldNotContain("\n");
        reopened.Map.Groups.Select(g => g.Title).ShouldBe(new[] { "Завод", "Цех", "Цех" });
    }

    [Fact]
    public void NewDeclarationMovesIntoCreatedNestedGroupInSemicolonSource()
    {
        const string input = "graph TD; subgraph plant [Завод]; direction LR; end; n1[\"Блок\"]";
        FlowchartGroup[] groups = [new(1, 0, "Контроль", "group1"), new(2, 1, "Ёжик", "group2")];
        FlowchartMembership.Read(input).TryApply(groups, new Dictionary<string, int> { ["n1"] = 2 }, out var result).ShouldBeTrue();
        var reopened = FlowchartMembership.Read(result);
        reopened.Map.Groups.Select(g => g.ParentIndex).ShouldBe(new[] { -1, 0, 1 });
        reopened.GroupOf("n1").ShouldBe(2);
        result.ShouldContain("direction LR");
        result.IndexOf("group2", StringComparison.Ordinal).ShouldBeLessThan(result.IndexOf("n1[", StringComparison.Ordinal));
    }

    [Fact]
    public void SharedEndpointBelongsToFirstClosingGroupAndCannotBeReclaimedAfterAMove()
    {
        const string input = "flowchart TB\nsubgraph first\n A --> B\nend\nsubgraph next\n B --> C\nend";
        var original = FlowchartMembership.Read(input);
        original.GroupOf("B").ShouldBe(0);
        original.TryApply([], new Dictionary<string, int> { ["B"] = -1 }, out var result).ShouldBeTrue();
        var restored = FlowchartMembership.Read(result);
        restored.GroupOf("A").ShouldBe(0);
        restored.GroupOf("B").ShouldBe(-1);
        restored.GroupOf("C").ShouldBe(1);
    }

    [Fact]
    public void AmbiguousScopedReferenceIsRejectedWithoutReplacingTheSource()
    {
        const string input = "flowchart LR\nsubgraph old\n A[Ёжик]\n A ~~~ C\nend";
        FlowchartMembership.Read(input).TryApply([], new Dictionary<string, int> { ["A"] = -1 }, out var result).ShouldBeFalse();
        result.ShouldBe(input);
    }

    [Fact]
    public void ParallelEndpointsAndModernShapesKeepTheirOwnersAndNamedEdgeMetadata()
    {
        const string input = "graph LR\nsubgraph one\n A & B --> C\n A e1@--> D\n e1@{ curve: step }\n M@{ shape: rect, label: \"Ёжик\" }\nend\nsubgraph two\nend\nM --> A";
        var old = FlowchartMembership.Read(input);
        old.GroupOf("M").ShouldBe(0);
        old.GroupOf("e1").ShouldBe(-1);
        old.TryApply([], new Dictionary<string, int> { ["A"] = 1, ["M"] = 1 }, out var result).ShouldBeTrue();
        var updated = FlowchartMembership.Read(result);
        updated.GroupOf("A").ShouldBe(1);
        updated.GroupOf("M").ShouldBe(1);
        updated.GroupOf("B").ShouldBe(0);
        updated.GroupOf("C").ShouldBe(0);
        result.ShouldContain("A & B --> C");
        result.ShouldContain("e1@{ curve: step }");
        result.ShouldContain("M@{ shape: rect, label: \"Ёжик\" }");
    }

    [Fact]
    public void GroupIdCanAppearInsideANodeLabel()
    {
        const string input = "flowchart TD\n  n1[\"group1\"]";
        FlowchartMembership.Read(input).TryApply([new(0, -1, "Цех", "group1")],
            new Dictionary<string, int> { ["n1"] = 0 }, out var result).ShouldBeTrue();
        FlowchartMembership.Read(result).GroupOf("n1").ShouldBe(0);
    }
}
