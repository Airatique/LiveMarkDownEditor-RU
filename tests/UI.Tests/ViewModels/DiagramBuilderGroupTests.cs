using Domain;
using Shouldly;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

public sealed class DiagramBuilderGroupTests
{
    private const string Source = "flowchart TB\nsubgraph plant [Завод]\n subgraph first [Цех]\n  A[Узел]:::hot --> B\n end\n subgraph second [Цех]\n end\nend\nclassDef hot fill:red";

    [Fact]
    public void SelectGroupAddDragSaveAndReopen()
    {
        var builder = new DiagramBuilderViewModel(Source);
        builder.SelectGroup(2);
        builder.AddNodeCommand.Execute(null);
        var added = builder.SelectedNode!;
        builder.GroupOf(added).ShouldBe(2);
        var block = builder.Nodes.Single(n => n.Id.Value == "A");
        builder.MoveNodeToGroup(block, 2).ShouldBeTrue();
        builder.MoveNodeToGroup(added, -1).ShouldBeTrue();
        builder.InsertCommand.Execute(null);
        var reopened = new DiagramBuilderViewModel(builder.Result.ShouldNotBeNull());
        reopened.GroupOf(reopened.Nodes.Single(n => n.Id.Value == "A")).ShouldBe(2);
        reopened.GroupOf(reopened.Nodes.Single(n => n.Id == added.Id)).ShouldBe(-1);
        reopened.GroupOf(reopened.Nodes.Single(n => n.Id.Value == "B")).ShouldBe(1);
    }

    [Fact]
    public void SameGroupAndReturningToOriginalGroupRestoreOriginalBytes()
    {
        var builder = new DiagramBuilderViewModel(Source);
        var block = builder.Nodes.First();
        builder.MoveNodeToGroup(block, 1).ShouldBeTrue();
        builder.MermaidSource.ShouldBe(Source);
        builder.MoveNodeToGroup(block, -1).ShouldBeTrue();
        builder.MoveNodeToGroup(block, 1).ShouldBeTrue();
        builder.MermaidSource.ShouldBe(Source);
        builder.CancelCommand.Execute(null);
        builder.Result.ShouldBeNull();
    }

    [Fact]
    public void CreateEmptyGroupsAndAddIntoSelectedChild()
    {
        var builder = new DiagramBuilderViewModel(null);
        builder.NewGroupTitle = "Добыча";
        builder.AddGroupCommand.Execute(null);
        builder.NewGroupTitle = "Скважина";
        builder.AddGroupCommand.Execute(null);
        builder.AddNodeCommand.Execute(null);
        builder.SelectedNode!.Label = "Кириллица: Ёжик, нефть, пласт, скважина";
        builder.InsertCommand.Execute(null);
        var model = FlowchartMembership.Read(builder.Result.ShouldNotBeNull());
        model.Map.Groups.Select(g => g.Title).ShouldBe(new[] { "Добыча", "Скважина" });
        model.Map.Groups[1].ParentIndex.ShouldBe(0);
        model.GroupOf(builder.SelectedNode.Id.Value).ShouldBe(1);
    }

    [Fact]
    public void RejectedDropLeavesPreviousEditsAndSelectionAvailableToSave()
    {
        var builder = new DiagramBuilderViewModel("flowchart TB\nsubgraph old\n A[Узел]\n A ~~~ B\nend\nsubgraph dest\nend");
        builder.SelectGroup(1);
        builder.AddNodeCommand.Execute(null);
        var prior = builder.MermaidSource;
        var node = builder.Nodes.First(n => n.Id.Value == "A");
        builder.SelectNode(node);
        builder.MoveNodeToGroup(node, 1).ShouldBeFalse();
        builder.GroupOf(node).ShouldBe(0);
        builder.SelectedNode.ShouldBe(node);
        builder.GroupMessage.ShouldNotBeEmpty();
        builder.InsertCommand.CanExecute(null).ShouldBeTrue();
        builder.InsertCommand.Execute(null);
        builder.Result.ShouldBe(prior);
    }

    [Fact]
    public void NewChildBeforeAnExistingSiblingKeepsBothDestinationIdentitiesOnReopen()
    {
        var builder = new DiagramBuilderViewModel(Source);
        builder.SelectGroup(1);
        builder.NewGroupTitle = "Трубопровод";
        builder.AddGroupCommand.Execute(null);
        builder.AddNodeCommand.Execute(null);
        string id = builder.SelectedNode!.Id.Value;
        builder.MoveNodeToGroup(builder.Nodes.First(n => n.Id.Value == "A"), 2).ShouldBeTrue();
        var saved = FlowchartMembership.Read(builder.MermaidSource);
        saved.Map.Groups[saved.GroupOf(id)].Title.ShouldBe("Трубопровод");
        saved.Map.Groups[saved.GroupOf("A")].MermaidId.ShouldBe("second");
        saved.Map.Groups[saved.GroupOf("B")].MermaidId.ShouldBe("first");
    }
}
