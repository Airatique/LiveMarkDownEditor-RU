using Shouldly;
using Xunit;

namespace Domain.Tests;

public sealed class FlowchartSourceTests
{
    [Fact]
    public void GraphParserAndBuilderReadTheSameStyledNodesAndEdges()
    {
        const string input = "%% примечание\ngraph LR\nsubgraph S\nA[Нефть]:::hot --> B --> C\nend\nclassDef hot fill:red";
        var source = FlowchartSource.Read(input).ShouldNotBeNull();
        DiagramGraph.TryParse(input, out var graph).ShouldBeTrue();
        graph.Nodes.ShouldBe(source.Graph.Nodes);
        graph.Edges.ShouldBe(source.Graph.Edges);
    }

    [Fact]
    public void EditNestedInlineDefinition_OnlyTouchesItsLabel()
    {
        const string input = "---\r\ntitle: Учёт\r\n---\r\n%% до заголовка\r\ngraph LR;\r\n  subgraph team [Сбор]\r\n    subgraph lab [Пласт]\r\n      direction BT\r\n      A[\"Кириллица: Ёжик, нефть, пласт, скважина\"]:::oil -->|да| B((\"Выход\"))\r\n    end\r\n  end\r\n  classDef oil fill:#ffc;\r\n  style team stroke:#111\r\n  %% A --> B\r\n";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.Graph.Nodes.Count.ShouldBe(2);
        var graph = doc.Graph.RenameNode(new NodeId("A"), "Добыча");
        doc.TryApply(graph, [0], out var result).ShouldBeTrue();
        result.ShouldBe(input.Replace("Кириллица: Ёжик, нефть, пласт, скважина", "Добыча"));
    }

    [Fact]
    public void ChangingOneChainLinkAndDirection_KeepsNamedEdgeAndGroupDirection()
    {
        const string input = "graph   LR; subgraph g; direction LR; A[\"A-->B\"] e1@-->|да| B:::cold --> C; end\nclassDef cold fill:#abc;\nclass e1 cold";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        var edges = doc.Graph.Edges.ToArray();
        edges[0] = new(edges[0].FromId, edges[0].ToId, "нет", EdgeKind.Dotted);
        var graph = DiagramGraph.Create(DiagramKind.Flowchart, FlowDirection.BottomUp, doc.Graph.Nodes, edges);
        doc.TryApply(graph, [0,1], out var result).ShouldBeTrue();
        result.ShouldBe(input.Replace("graph   LR", "graph   BT").Replace("e1@-->|да|", "e1@-.->|нет|"));
    }

    [Fact]
    public void RemovingMiddleNode_PreservesRemainingInlineDeclarationsAndScopedStyles()
    {
        const string input = "flowchart TB\nsubgraph S\n A[Начало]:::hot --> B{Проверка} --> C[Конец]\nend\nC --> D\nclassDef hot fill:red\nclass A,B hot\nstyle B stroke:red\nlinkStyle 0,2 stroke:blue";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.RemoveNode(new NodeId("B")), [2], out var result).ShouldBeTrue();
        result.ShouldContain("class A hot");
        result.ShouldContain("linkStyle 0 stroke:blue");
        result.ShouldNotContain("style B");
        var reopened = FlowchartSource.Read(result).ShouldNotBeNull();
        reopened.Graph.Nodes.Select(n => n.Id.Value).ShouldBe(new[] {"A","C","D"});
        reopened.Graph.Edges.Single().ToId.Value.ShouldBe("D");
        result.IndexOf("C[Конец]", StringComparison.Ordinal).ShouldBeLessThan(result.IndexOf("end", StringComparison.Ordinal));
    }

    [Fact]
    public void OpaqueStatement_StaysVerbatimAndBlocksDeletingReferencedNodes()
    {
        const string input = "flowchart LR\nA[Начало]\nB[Конец]\nA & B --> X & Y\n%% исходные связи";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.RenameNode(new NodeId("A"), "Старт"), [], out var renamed).ShouldBeTrue();
        renamed.ShouldContain("A & B --> X & Y");
        doc.TryApply(doc.Graph.RemoveNode(new NodeId("A")), [], out var unchanged).ShouldBeFalse();
        unchanged.ShouldBe(input);
    }

    [Fact]
    public void LiteralCommentAndSemicolonInsideLabel_StayWithThatNode()
    {
        const string input = "flowchart TD\n A[\"100%%; стрелка -->\"]:::blue --> B; %% конец\n";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.SetNodeShape(new NodeId("A"), NodeShape.Diamond), [0], out var result).ShouldBeTrue();
        result.ShouldBe(input.Replace("[\"100%%; стрелка -->\"]", "{\"100%%; стрелка -->\"}"));
    }

    [Fact]
    public void RepeatedDeclaration_ChangesOnlyTheEffectiveLabelAndKeepsTagsAndSpacing()
    {
        const string input = "graph LR\n A[Первый]:::early\n subgraph G\n  A   [\"Итог\"]:::last --> B\n end\nclassDef last fill:red";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.RenameNode(new NodeId("A"), "Новый итог"), [0], out var result).ShouldBeTrue();
        result.ShouldBe(input.Replace("Итог", "Новый итог"));
    }

    [Fact]
    public void GroupEndpoint_StillCountsForGlobalEdgeStyleIndices()
    {
        const string input = "graph LR\nsubgraph G\n A --> B\nend\nG --> C\nC --> D\nlinkStyle 1,2 stroke:red";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.RemoveEdge(doc.Graph.Edges[0]), [1], out var result).ShouldBeTrue();
        result.ShouldContain("G --> C");
        result.ShouldContain("linkStyle 0,1 stroke:red");
    }

    [Fact]
    public void UnknownShapeThatDefinesTheSameNode_DoesNotSilentlyMaskARename()
    {
        const string input = "flowchart LR\nA[Насос] --> B\nA@{ shape: hex, label: \"Последнее объявление\" }\nclassDef pump fill:red";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.RenameNode(new NodeId("A"), "Новый"), [0], out var unchanged).ShouldBeFalse();
        unchanged.ShouldBe(input);
        doc.TryApply(doc.Graph.RenameNode(new NodeId("B"), "Приём"), [0], out var result).ShouldBeTrue();
        result.ShouldContain("A@{ shape: hex, label: \"Последнее объявление\" }");
    }

    [Fact]
    public void DeletingNamedEdge_RemovesOnlyItsMetadataAndClassAssignment()
    {
        const string input = "graph LR\nA e1@--> B\nB e2@--> C\ne1@{ curve: step }\ne2@{ curve: basis }\nclass e1,e2 thick\nclassDef thick stroke-width:4px";
        var doc = FlowchartSource.Read(input).ShouldNotBeNull();
        doc.TryApply(doc.Graph.RemoveEdge(doc.Graph.Edges[0]), [1], out var result).ShouldBeTrue();
        result.ShouldNotContain("e1@");
        result.ShouldContain("e2@{ curve: basis }");
        result.ShouldContain("class e2 thick");
    }
}
