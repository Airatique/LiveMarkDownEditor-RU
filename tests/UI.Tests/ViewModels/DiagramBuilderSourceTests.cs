using Domain;
using Shouldly;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

public sealed class DiagramBuilderSourceTests
{
    [Fact]
    public void EditingStyledInlineNode_KeepsGroupCommentAndStylesInPreviewAndResult()
    {
        const string source = "%% Автор\r\ngraph LR;\r\n  subgraph team [Технологи]\r\n    direction TB\r\n    A[\"Ёжик\"]:::oil --> B{Готово?}\r\n  end\r\n  classDef oil fill:#ffc;\r\n  style team stroke:#123;\r\n";
        var builder = new DiagramBuilderViewModel(source);
        builder.CanEditGraph.ShouldBeTrue();
        builder.Nodes.Single(n => n.Id.Value == "A").Label = "Учёт нефти";
        var expected = source.Replace("Ёжик", "Учёт нефти");
        builder.MermaidSource.ShouldBe(expected);
        builder.InsertCommand.CanExecute(null).ShouldBeTrue();
        builder.InsertCommand.Execute(null);
        builder.Result.ShouldBe(expected);
    }

    [Fact]
    public void RemovingOneOfTwoIdenticalEdges_KeepsTheOtherEdgesOwnStyle()
    {
        const string source = "flowchart TB\n  A --> B\n  A --> B\n  linkStyle 0 stroke:red\n  linkStyle 1 stroke:blue";
        var builder = new DiagramBuilderViewModel(source);
        builder.SelectEdge(builder.Edges[0]);
        builder.DeleteSelectedCommand.Execute(null);
        builder.InsertCommand.Execute(null);
        builder.Result.ShouldNotBeNull().ShouldContain("linkStyle 0 stroke:blue");
        builder.Result!.ShouldNotContain("stroke:red");
        new DiagramBuilderViewModel(builder.Result).Edges.Count.ShouldBe(1);
    }

    [Fact]
    public void NewNodesAvoidSubgraphNamesAndRetiredIds()
    {
        var builder = new DiagramBuilderViewModel("flowchart TB\nsubgraph n1 [Цех]\n n2[Блок]\nend");
        builder.SelectNode(builder.Nodes.Single());
        builder.DeleteSelectedCommand.Execute(null);
        builder.AddNodeCommand.Execute(null);
        builder.SelectedNode!.Id.Value.ShouldBe("n3");
        builder.MermaidSource.ShouldContain("end\n");
    }

    [Fact]
    public void ConversionToDifferentKind_StillRequiresConsentForStyledSource()
    {
        var builder = new DiagramBuilderViewModel("flowchart LR\nA[Блок]\n%% комментарий");
        builder.Kind = DiagramKind.StateDiagram;
        builder.InsertCommand.CanExecute(null).ShouldBeFalse();
        builder.AllowConversion = true;
        builder.InsertCommand.CanExecute(null).ShouldBeTrue();
    }
}
