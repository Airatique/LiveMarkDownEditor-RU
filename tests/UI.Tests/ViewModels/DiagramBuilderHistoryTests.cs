using Domain;
using Shouldly;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

public sealed class DiagramBuilderHistoryTests
{
    private const string Source = "graph LR\r\n%% Кириллица: Ёжик, нефть, пласт, скважина\r\nsubgraph P [Цех]\r\n subgraph G [Смена]\r\n  subgraph U [Участок]\r\n   A[Насос]:::work\r\n  end\r\n  K[Клапан]\r\n end\r\nend\r\nsubgraph T [Цех]\r\n B[Склад]\r\nend\r\nA e1@--> B\r\nB --> G\r\nG --> K\r\nclassDef work fill:#efd\r\nstyle G fill:#cef\r\nlinkStyle 0,2 stroke:#abc\r\n";

    private static int Group(DiagramBuilderViewModel vm, string id) =>
        FlowchartGroupMap.Read(vm.MermaidSource).Groups.Single(g => g.MermaidId == id).Index;

    [Fact]
    public void UndoAndRedoRestoreEveryByteAndSelectTheEditedBranchAtEachStep()
    {
        var vm = new DiagramBuilderViewModel(Source);
        vm.UndoCommand.CanExecute(null).ShouldBeFalse();
        vm.RedoCommand.CanExecute(null).ShouldBeFalse();
        vm.UndoCommand.Execute(null);
        var node = vm.Nodes.Single(n => n.Id.Value == "A");
        vm.MoveNode(node, 215, 83);
        vm.RenameGroup(Group(vm, "G"), "Ночная смена").ShouldBeTrue();
        string renamed = vm.MermaidSource;
        vm.MoveGroup(Group(vm, "G"), Group(vm, "T")).ShouldBeTrue();
        string moved = vm.MermaidSource;
        vm.RemoveGroup(Group(vm, "G")).ShouldBeTrue();
        string removed = vm.MermaidSource;
        removed.ShouldNotContain("style G");

        CheckUndo(moved, "Ночная смена");
        CheckUndo(renamed, "Ночная смена");
        CheckUndo(Source, "Смена");
        vm.UndoCommand.CanExecute(null).ShouldBeFalse();
        CheckRedo(renamed, "Ночная смена");
        CheckRedo(moved, "Ночная смена");
        CheckRedo(removed, "Цех (T)");
        vm.RedoCommand.CanExecute(null).ShouldBeFalse();
        vm.Nodes.ShouldContain(node);
        (node.X, node.Y).ShouldBe((215d, 83d));
        vm.Result.ShouldBeNull();
        vm.InsertCommand.Execute(null);
        vm.Result.ShouldBe(removed);

        void CheckUndo(string text, string selected)
        {
            vm.UndoCommand.CanExecute(null).ShouldBeTrue();
            vm.UndoCommand.Execute(null);
            vm.MermaidSource.ShouldBe(text);
            vm.TargetGroupPath.ShouldEndWith(selected);
        }
        void CheckRedo(string text, string selected)
        {
            vm.RedoCommand.CanExecute(null).ShouldBeTrue();
            vm.RedoCommand.Execute(null);
            vm.MermaidSource.ShouldBe(text);
            vm.TargetGroupPath.ShouldEndWith(selected);
        }
    }

    [Fact]
    public void SelectionCancelledTypingNoOpsAndInvalidDropsKeepRedoButANewEditBranches()
    {
        var vm = new DiagramBuilderViewModel(Source);
        vm.RenameGroup(Group(vm, "G"), "Новое").ShouldBeTrue();
        vm.UndoCommand.Execute(null);
        vm.SelectGroup(Group(vm, "G"));
        vm.BeginGroupRenameCommand.Execute(null);
        vm.EditedGroupTitle = "Черновик";
        vm.CancelGroupRenameCommand.Execute(null);
        vm.MoveGroup(Group(vm, "G"), Group(vm, "U")).ShouldBeFalse();
        vm.RenameGroup(Group(vm, "G"), "Смена").ShouldBeTrue();
        vm.MoveGroup(Group(vm, "G"), Group(vm, "P")).ShouldBeTrue();
        vm.RedoCommand.CanExecute(null).ShouldBeTrue();
        vm.UndoCommand.CanExecute(null).ShouldBeFalse();
        vm.MoveGroup(Group(vm, "G"), FlowchartGroup.Root).ShouldBeTrue();
        vm.RedoCommand.CanExecute(null).ShouldBeFalse();
        vm.RedoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(Source);
        vm.CancelCommand.Execute(null);
        vm.Result.ShouldBeNull();
        new DiagramBuilderViewModel(Source).RedoCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void InterleavedDraftGroupNodeAndConnectionHaveIndependentHistory()
    {
        var vm = new DiagramBuilderViewModel(Source);
        vm.SelectGroup(Group(vm, "U"));
        vm.NewGroupTitle = "Дежурный";
        vm.AddGroupCommand.Execute(null);
        string added = vm.MermaidSource;
        vm.AddNodeCommand.Execute(null);
        var n = vm.SelectedNode!;
        vm.MoveNode(n, 411, 291);
        string withNode = vm.MermaidSource;
        vm.Connect(n, vm.Nodes.Single(x => x.Id.Value == "B"));
        string withEdge = vm.MermaidSource;
        vm.RenameGroup(4, "Мастер").ShouldBeTrue(); // Draft groups use creation order in the tree.
        string renamed = vm.MermaidSource;
        vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(withEdge);
        vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(withNode);
        vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(added);
        vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(Source);
        for (int i = 0; i < 4; i++) vm.RedoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(renamed);
        vm.UndoCommand.Execute(null);
        var restored = vm.Nodes.Single(x => x.Id == n.Id);
        (restored.X, restored.Y).ShouldBe((411d, 291d));
        restored.Label = "Другой блок";
        vm.RedoCommand.CanExecute(null).ShouldBeFalse();
        vm.MermaidSource.ShouldContain("Другой блок");
        vm.MermaidSource.ShouldContain("e1@-->");
        FlowchartMembership.Read(vm.MermaidSource).GroupOf(n.Id.Value).ShouldBe(Group(vm, "group1"));
    }

    [Fact]
    public void RejectedMembershipChangeLeavesRedoAvailableAndKeepsTheOriginalText()
    {
        const string input = "flowchart TB\nsubgraph old\n A[Узел]\n A ~~~ B\nend\nsubgraph dest\nend";
        var vm = new DiagramBuilderViewModel(input);
        vm.RenameGroup(1, "Назначение").ShouldBeTrue();
        string renamed = vm.MermaidSource;
        vm.UndoCommand.Execute(null);
        vm.MoveNodeToGroup(vm.Nodes.First(n => n.Id.Value == "A"), 1).ShouldBeFalse();
        vm.MermaidSource.ShouldBe(input);
        vm.RedoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(renamed);
    }

    [Fact]
    public void ChangingDiagramKindAfterAGroupEditCanBeUndoneWithoutConvertingAuthoredSource()
    {
        var vm = new DiagramBuilderViewModel(Source);
        vm.RenameGroup(Group(vm, "G"), "Ночь").ShouldBeTrue();
        string renamed = vm.MermaidSource;
        vm.Kind = DiagramKind.StateDiagram;
        string converted = vm.MermaidSource;
        vm.InsertCommand.CanExecute(null).ShouldBeFalse();
        vm.UndoCommand.Execute(null);
        vm.Kind.ShouldBe(DiagramKind.Flowchart);
        vm.MermaidSource.ShouldBe(renamed);
        vm.InsertCommand.CanExecute(null).ShouldBeTrue();
        vm.RedoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(converted);
        vm.InsertCommand.CanExecute(null).ShouldBeFalse();
        vm.UndoCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(Source);
    }

    [Fact]
    public void LastHundredEditsRemainAvailableInOrder()
    {
        var vm = new DiagramBuilderViewModel("flowchart TB\nsubgraph G [Исходная]\n A\nend");
        vm.RenameGroup(0, "Группа 1").ShouldBeTrue();
        string oldest = vm.MermaidSource;
        for (int i = 2; i <= 101; i++) vm.RenameGroup(0, $"Группа {i}").ShouldBeTrue();
        string latest = vm.MermaidSource;
        for (int i = 0; i < 100; i++) vm.UndoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(oldest);
        vm.UndoCommand.CanExecute(null).ShouldBeFalse();
        for (int i = 0; i < 100; i++) vm.RedoCommand.Execute(null);
        vm.MermaidSource.ShouldBe(latest);
        vm.RedoCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void CanvasLayoutChangedBetweenUndoAndRedoSurvivesADeletedNodeBeingRestored()
    {
        var vm = new DiagramBuilderViewModel("flowchart TB\nsubgraph G [Цех]\n A[Насос]\nend");
        vm.RenameGroup(0, "Цех № 2").ShouldBeTrue();
        vm.UndoCommand.Execute(null);
        var node = vm.Nodes.Single();
        vm.MoveNode(node, 428, 290);
        vm.RedoCommand.Execute(null);
        vm.SelectNode(node);
        vm.DeleteSelectedCommand.Execute(null);
        vm.UndoCommand.Execute(null);
        var restored = vm.Nodes.Single();
        (restored.X, restored.Y).ShouldBe((428d, 290d));
    }
}
