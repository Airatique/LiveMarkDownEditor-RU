using Domain;
using Shouldly;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

public sealed class DiagramBuilderGroupEditingTests
{
    private const string Input = "graph LR\nsubgraph P [Цех]\n A[Начало]:::hot --> B\n subgraph Q [Часть]\n X[Клапан]\n end\nend\nsubgraph T [Цех]\n C[Учёт]\nend\nclassDef hot fill:red";

    [Fact]
    public void GroupOperationsComposeWithDraftNodesConnectionsAndLaterEdits()
    {
        var vm = new DiagramBuilderViewModel(Input);
        vm.SelectGroup(1);
        vm.NewGroupTitle = "Пост";
        vm.AddGroupCommand.Execute(null);
        vm.AddNodeCommand.Execute(null);
        var node = vm.SelectedNode!;
        vm.Connect(node, vm.Nodes.Single(n => n.Id.Value == "X"));
        vm.MoveNode(node, 188, 99);
        vm.RenameGroup(3, "Пост № 2").ShouldBeTrue();
        int Group(string id) => FlowchartGroupMap.Read(vm.MermaidSource).Groups.Single(g => g.MermaidId == id).Index;
        vm.MoveGroup(Group("Q"), Group("T")).ShouldBeTrue();
        vm.RemoveGroup(Group("P")).ShouldBeTrue();
        node.X.ShouldBe(188);
        node.Label = "Кириллица: Ёжик, нефть, пласт, скважина";
        vm.SelectGroup(Group("T"));
        vm.AddNodeCommand.Execute(null);
        vm.InsertCommand.CanExecute(null).ShouldBeTrue();
        vm.InsertCommand.Execute(null);
        var saved = vm.Result.ShouldNotBeNull();
        var reopened = new DiagramBuilderViewModel(saved);
        var map = FlowchartMembership.Read(saved);
        map.GroupOf("A").ShouldBe(-1);
        map.Map.Groups[map.GroupOf(node.Id.Value)].Title.ShouldBe("Пост № 2");
        reopened.Nodes.Single(n => n.Id == node.Id).Label.ShouldBe(node.Label);
        reopened.Edges.Count.ShouldBe(2);
        saved.ShouldContain("classDef hot fill:red");
    }

    [Fact]
    public void InvalidDropKeepsOtherEditsAndCancelReturnsNoDocument()
    {
        var vm = new DiagramBuilderViewModel(Input);
        vm.RenameGroup(0, "Бурение").ShouldBeTrue();
        var before = vm.MermaidSource;
        vm.MoveGroup(0, 1).ShouldBeFalse();
        vm.MermaidSource.ShouldBe(before);
        vm.InsertCommand.CanExecute(null).ShouldBeTrue();
        vm.CancelCommand.Execute(null);
        vm.Result.ShouldBeNull();
    }

    [Fact]
    public void MovingAGroupRequestsKeyboardFocusOnTheMovedRowInTheRebuiltTree()
    {
        var vm = new DiagramBuilderViewModel(Input);
        vm.MoveGroup(1, 2).ShouldBeTrue();
        var destination = vm.GroupRoots[0].Children.OfType<DiagramGroupViewModel>().Single(g => g.Label.Contains("(T)"));
        var moved = destination.Children.OfType<DiagramGroupViewModel>().Single();
        moved.IsTarget.ShouldBeTrue();
        moved.TreeFocusRequest.ShouldNotBeNull();
        vm.SelectGroup(destination.Index);
        moved.TreeFocusRequest.ShouldBeNull();
    }
}
