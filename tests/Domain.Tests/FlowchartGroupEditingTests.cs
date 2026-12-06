using Shouldly;
using Xunit;

namespace Domain.Tests;

public sealed class FlowchartGroupEditingTests
{
    private const string Source = "flowchart LR\r\nsubgraph Factory [Завод]\r\n subgraph Old [Цех]\r\n  direction TB\r\n  %% Кириллица: Ёжик, нефть, пласт, скважина\r\n  subgraph Pump [Насосная]\r\n   A[\"Насос\"]:::work e1@-->|поток| B[Нефть]\r\n  end\r\n end\r\nend\r\nsubgraph Control [Цех]\r\n C[Учёт] --> D\r\nend\r\nclassDef work fill:#83d6bd\r\nstyle Old stroke:#123456\r\nlinkStyle 0 stroke:red\r\nlinkStyle 1 stroke:blue\r\n";

    [Fact]
    public void Rename_ChangesOnlyTitleAndKeepsGroupIdAndAllReferences()
    {
        var old = FlowchartMembership.Read(Source);
        old.TryRenameGroup(1, "Цех \"Ёжик\" № 2", out var result).ShouldBeTrue();
        result.ShouldBe(Source.Replace("Old [Цех]", "Old [\"Цех #quot;Ёжик#quot; № 2\"]"));
        FlowchartGroupMap.Read(result).Groups[1].Title.ShouldBe("Цех \"Ёжик\" № 2");
    }

    [Fact]
    public void Rename_ImplicitGroupRetainsOriginalMermaidId()
    {
        const string input = "graph TD; subgraph Цех добычи; A[Нефть]; end; style subGraph0 fill:red";
        FlowchartMembership.Read(input).TryRenameGroup(0, "Контроль", out var result).ShouldBeTrue();
        FlowchartGroupMap.Read(result).Groups[0].MermaidId.ShouldBe("subGraph0");
        result.ShouldContain("style subGraph0 fill:red");
    }

    [Fact]
    public void AddThenRename_NestedImplicitGroupAndItsReferencesKeepTheirOriginalIdentity()
    {
        const string input = "graph TD\nsubgraph plant\n A\nend\nsubgraph Группа контроля\n C\nend\nstyle subGraph1 fill:red";
        FlowchartMembership.Read(input).TryApply([new(2, 0, "Подготовка", "group1")],
            new Dictionary<string, int>(), out var added).ShouldBeTrue();
        var current = FlowchartMembership.Read(added);
        current.Map.RuntimeId(current.GroupOf("C")).ShouldBe("subGraph1");
        current.TryRenameGroup(current.GroupOf("C"), "Контроль", out var renamed).ShouldBeTrue();
        renamed.ShouldContain("subgraph subGraph1 [\"Контроль\"]");
        renamed.ShouldContain("style subGraph1 fill:red");
    }

    [Fact]
    public void RemovingAGroupPromotesItsNodesEvenWhenAnotherGroupAlsoReferencesThem()
    {
        const string input = "graph LR; subgraph one; A --> B; end; subgraph two; B --> C; end; linkStyle 1 stroke:blue";
        FlowchartMembership.Read(input).TryRemoveGroup(0, out var output, out int parent).ShouldBeTrue();
        var edited = FlowchartMembership.Read(output);
        parent.ShouldBe(-1);
        edited.GroupOf("A").ShouldBe(-1);
        edited.GroupOf("B").ShouldBe(-1);
        edited.GroupOf("C").ShouldBe(0);
        output.ShouldContain("linkStyle 1 stroke:blue");
    }

    [Fact]
    public void Delete_ParallelGroupEndpointsPreserveCartesianEdgeStylesAndNamedEdgeIdentity()
    {
        const string input = "graph LR\nsubgraph G\n X\nend\nA & G gone@--> B & C\nB & C kept@--> A & G\nlinkStyle 0,1 stroke:red\nlinkStyle 2,3 stroke:orange\nlinkStyle 4,6 stroke:blue\ngone@{ curve: step }\nkept@{ curve: linear }";
        FlowchartMembership.Read(input).TryRemoveGroup(0, out var output, out _).ShouldBeTrue();
        output.ShouldContain("A --> B & C");
        output.ShouldContain("B & C kept@--> A");
        output.ShouldContain("linkStyle 0,1 stroke:red");
        output.ShouldContain("linkStyle 2,3 stroke:blue");
        output.ShouldContain("kept@{ curve: linear }");
        output.ShouldNotContain("gone@");
        output.ShouldNotContain("stroke:orange");
    }

    [Fact]
    public void MovePreservesQuotedMultilineLabelsAndInlineClosingComments()
    {
        const string input = "%% document\r\ngraph LR; subgraph src; subgraph nested; A[\"строка;\r\nend %% текст\"]; end; %% конец ветви\r\nend; subgraph dest; end %% конец схемы\r\n";
        FlowchartMembership.Read(input).TryMoveGroup(1, 2, out var output, out int index).ShouldBeTrue();
        var next = FlowchartMembership.Read(output);
        next.Map.Groups[next.Map.Groups[index].ParentIndex].MermaidId.ShouldBe("dest");
        output.ShouldContain("A[\"строка;\r\nend %% текст\"]");
        output.ShouldContain("end; %% конец ветви");
        output.ShouldContain("end %% конец схемы");
    }

    [Fact]
    public void MovingABareNodePastItsClassKeepsTheClassAssignmentEffective()
    {
        const string input = "graph LR\nsubgraph first\n A\nend\nclass A hot\nsubgraph second\n B\nend\nclassDef hot fill:red";
        FlowchartMembership.Read(input).TryMoveGroup(0, 1, out var output, out _).ShouldBeTrue();
        int declaration = output.IndexOf("\n A\n", StringComparison.Ordinal);
        declaration.ShouldBeGreaterThanOrEqualTo(0);
        declaration.ShouldBeLessThan(output.IndexOf("class A hot", StringComparison.Ordinal));
    }

    [Fact]
    public void MoveWholeSubtree_PreservesDirectMembershipShapesGlobalEdgeOrderAndStyles()
    {
        FlowchartMembership.Read(Source).TryMoveGroup(1, 3, out var result, out var selection).ShouldBeTrue();
        var tree = FlowchartMembership.Read(result);
        var byId = tree.Map.Groups.ToDictionary(g => g.MermaidId!);
        byId["Old"].ParentIndex.ShouldBe(byId["Control"].Index);
        byId["Pump"].ParentIndex.ShouldBe(byId["Old"].Index);
        selection.ShouldBe(byId["Old"].Index);
        tree.GroupOf("A").ShouldBe(byId["Pump"].Index);
        tree.GroupOf("B").ShouldBe(byId["Pump"].Index);
        tree.GroupOf("C").ShouldBe(byId["Control"].Index);
        result.ShouldContain("direction TB");
        result.ShouldContain("%% Кириллица: Ёжик, нефть, пласт, скважина");
        result.IndexOf("e1@", StringComparison.Ordinal).ShouldBeLessThan(result.IndexOf("C[Учёт] --> D", StringComparison.Ordinal));
        result.ShouldContain("style Old stroke:#123456");
        result.ShouldContain("linkStyle 1 stroke:blue");
        result.Replace("\r\n", "").ShouldNotContain("\n");
    }

    [Fact]
    public void Remove_UnwrapsChildrenAndRemovesOnlyTheDeletedGroupsDirectionAndStyles()
    {
        const string input = "graph LR; subgraph outer; direction RL; subgraph mid; direction TB; A[Блок]; subgraph inner; direction BT; B; end; end; end; style mid fill:red; class mid,A hot";
        FlowchartMembership.Read(input).TryRemoveGroup(1, out var result, out var selected).ShouldBeTrue();
        var tree = FlowchartMembership.Read(result);
        tree.Map.Groups.Select(g => g.MermaidId).ShouldBe(new[] { "outer", "inner" });
        tree.Map.Groups[1].ParentIndex.ShouldBe(0);
        tree.GroupOf("A").ShouldBe(0);
        tree.GroupOf("B").ShouldBe(1);
        selected.ShouldBe(0);
        result.ShouldNotContain("direction TB");
        result.ShouldContain("direction BT");
        result.ShouldContain("direction RL");
        result.ShouldContain("class A hot");
        result.ShouldNotContain("style mid");
    }

    [Fact]
    public void MoveAcrossSiblings_PreservesSharedEndpointAndImplicitGroupIdentities()
    {
        const string input = "flowchart TD\nsubgraph Первая группа\n  A --> B\nend\nsubgraph Вторая группа\n  B --> C\nend\nsubgraph Target\nend\nstyle subGraph0 fill:#abc";
        FlowchartMembership.Read(input).TryMoveGroup(0, 2, out var result, out int index).ShouldBeTrue();
        var edited = FlowchartMembership.Read(result);
        edited.Map.Groups[index].MermaidId.ShouldBe("subGraph0");
        edited.GroupOf("B").ShouldBe(index);
        edited.Map.Groups[edited.GroupOf("C")].MermaidId.ShouldBe("subGraph1");
    }

    [Theory]
    [InlineData(-1, 0)] [InlineData(0, 0)] [InlineData(0, 2)] [InlineData(1, 2)] [InlineData(1, 99)]
    public void Move_RejectsRootAndCyclesWithoutMutatingSource(int from, int to)
    {
        FlowchartMembership.Read(Source).TryMoveGroup(from, to, out var result, out _).ShouldBeFalse();
        result.ShouldBe(Source);
    }

    [Fact]
    public void SameParentRenameAndCancelledOperationsLeaveTheOriginalSourceUntouched()
    {
        var tree = FlowchartMembership.Read(Source);
        tree.TryMoveGroup(2, 1, out var result, out int selected).ShouldBeTrue();
        selected.ShouldBe(2);
        result.ShouldBe(Source);
        tree.TryRenameGroup(2, "Насосная", out result).ShouldBeTrue();
        result.ShouldBe(Source);
        tree.TryRenameGroup(-1, "Корень", out result).ShouldBeFalse();
        tree.TryRenameGroup(1, "x\nend", out result).ShouldBeFalse();
        tree.TryRemoveGroup(-1, out result, out _).ShouldBeFalse();
        result.ShouldBe(Source);
    }
}
