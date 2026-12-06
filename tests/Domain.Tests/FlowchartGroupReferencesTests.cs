using Domain;
using Shouldly;
using Xunit;

namespace Domain.Tests;

/// <summary>
/// Tests for <see cref="FlowchartGroupReferences"/>, which cleans references before the caller
/// unwraps the selected Flowchart Group without deleting its contents (INV-103).
/// </summary>
public sealed class FlowchartGroupReferencesTests
{
    [Fact]
    public void TryRemove_WithoutReferences_ReturnsIdenticalCrlfSource_INV103()
    {
        const string source = "%% G --> outside\r\nflowchart LR\r\nsubgraph G [Цех]\r\n direction TB\r\n A[\"G\"]:::G\r\nend\r\nB --> A\r\nclassDef G fill:#ffc\r\nlinkStyle 00 stroke:red\r\n";

        Removed(source, "G").ShouldBe(source);
    }

    [Fact]
    public void TryRemove_StandaloneReference_PreservesStructureAndSemicolonSeparators_INV103()
    {
        const string source = "graph TD; subgraph G; direction LR; A[Ёжик]; G; B[Нефть]; end; C[Конец]";
        const string expected = "graph TD; subgraph G; direction LR; A[Ёжик];  B[Нефть]; end; C[Конец]";

        Removed(source, "G").ShouldBe(expected);
    }

    [Fact]
    public void TryRemove_ImplicitGroupGeneratedId_CleansReferencesWithoutTouchingHeader_INV103()
    {
        const string source = "flowchart LR\nsubgraph Цех северный\n A[Ёжик]\nend\nsubGraph0 --> B[Приём]\nstyle subGraph0 stroke:red\n";
        string expected = source
            .Replace("subGraph0 --> B[Приём]", "B[Приём]")
            .Replace("style subGraph0 stroke:red", "");

        string result = Removed(source, "subGraph0");

        result.ShouldBe(expected);
        result.ShouldContain("subgraph Цех северный");
        result.ShouldContain("A[Ёжик]");
    }

    [Fact]
    public void TryRemove_ImplicitGroups_UseClosingOrderRuntimeIds_INV103()
    {
        const string source = "flowchart LR\nsubgraph Внешняя группа\n subgraph Внутренняя группа\n  A[Ёжик]\n end\nend\nstyle subGraph0 stroke:green\nstyle subGraph1 stroke:red\n";
        string expected = source.Replace("style subGraph1 stroke:red", "");

        string result = Removed(source, "subGraph1");

        result.ShouldBe(expected);
        result.ShouldContain("style subGraph0 stroke:green");
    }

    [Theory]
    [InlineData("G --> A[А] --> B[Б]", "A[А] --> B[Б]")]
    [InlineData("A[А] --> B[Б] --> G", "A[А] --> B[Б]")]
    [InlineData("A[А] --> G --> B[Б] --> C[В]", "A[А]; B[Б] --> C[В]")]
    [InlineData("A[А] --> G", "A[А]")]
    [InlineData("G --> A[А]", "A[А]")]
    public void TryRemove_GroupInChain_RemovesOnlyIncidentLinksAndRetainsDeclarations_INV103(
        string statement,
        string expectedStatement)
    {
        string source = $"flowchart LR\nsubgraph G\n {statement}\nend";
        string expected = $"flowchart LR\nsubgraph G\n {expectedStatement}\nend";

        Removed(source, "G").ShouldBe(expected);
    }

    [Fact]
    public void TryRemove_IncidentNamedEdges_CleansTheirMetadataAndDirectivesOnly_INV103()
    {
        const string originalChain = " A[Исход]:::hot e1@-->|один| G e2@-.-> B{Выбор}:::cold e3@==>|два| C[Конец]";
        const string expectedChain = " A[Исход]:::hot; B{Выбор}:::cold e3@==>|два| C[Конец]";
        const string source = "flowchart LR\nsubgraph G\n A[Исход]:::hot e1@-->|один| G e2@-.-> B{Выбор}:::cold e3@==>|два| C[Конец]\nend\ne1@{ curve: step }\ne2@{ curve: basis }\ne3@{ curve: linear }\nclass G,A,e1,e2,e3 shared\nstyle e1 stroke:red\nstyle e2 stroke:blue\nstyle e3 stroke:green\nclick e1 \"https://example/e1\"\nclick e3 \"https://example/e3\"\nclassDef shared fill:#fff";
        string expected = source
            .Replace(originalChain, expectedChain)
            .Replace("e1@{ curve: step }", "")
            .Replace("e2@{ curve: basis }", "")
            .Replace("class G,A,e1,e2,e3 shared", "class A,e3 shared")
            .Replace("style e1 stroke:red", "")
            .Replace("style e2 stroke:blue", "")
            .Replace("click e1 \"https://example/e1\"", "");

        Removed(source, "G").ShouldBe(expected);
    }

    [Fact]
    public void TryRemove_Directives_DistinguishesTargetsFromLabelsClassesUrlsAndComments_INV103()
    {
        const string source = "flowchart LR\nsubgraph hot\n A[\"hot\"]:::hot\nend\nclassDef hot fill:#ffc\nclass hot,A hot\nclass A hot\nstyle hot stroke:red\nclick hot \"https://example/hot\"\nclick A \"https://example/hot\"\nhot@{ shape: rect, label: \"hot\" }\n%% hot --> A\nhotish --> A\nHot --> A\nhot --> A\n";
        string expected = source
            .Replace("class hot,A hot", "class A hot")
            .Replace("style hot stroke:red", "")
            .Replace("click hot \"https://example/hot\"", "")
            .Replace("hot@{ shape: rect, label: \"hot\" }", "")
            .Replace("\nhot --> A\n", "\nA\n");

        string result = Removed(source, "hot");

        result.ShouldBe(expected);
        result.ShouldContain("A[\"hot\"]:::hot");
        result.ShouldContain("classDef hot fill:#ffc");
        result.ShouldContain("click A \"https://example/hot\"");
        result.ShouldContain("%% hot --> A");
        result.ShouldContain("Hot --> A");
    }

    [Fact]
    public void TryRemove_RemovedLinks_ReindexesGlobalStylesIncludingOtherGroupEndpoints_INV103()
    {
        const string source = "graph LR\nsubgraph G\n A --> B\nend\nsubgraph H\n D\nend\nG --> C\nH --> D\nC --> E\nlinkStyle 00, 1, 2,3 stroke:red\nlinkStyle 1 stroke:blue\n";
        const string expected = "graph LR\nsubgraph G\n A --> B\nend\nsubgraph H\n D\nend\nC\nH --> D\nC --> E\nlinkStyle 00, 1,2 stroke:red\n\n";

        Removed(source, "G").ShouldBe(expected);
    }

    [Fact]
    public void TryRemove_WithoutRemovedLinks_DoesNotReindexLinkStyles_INV103()
    {
        const string source = "flowchart LR\nsubgraph G\n A\nend\nB --> C\nlinkStyle 00,\t0 stroke:red\nstyle G fill:red";
        const string expected = "flowchart LR\nsubgraph G\n A\nend\nB --> C\nlinkStyle 00,\t0 stroke:red\n";

        Removed(source, "G").ShouldBe(expected);
    }

    [Fact]
    public void TryRemove_UnrelatedUnknownLink_SurvivesWhenNoIndexedStyleNeedsRenumbering_INV103()
    {
        const string source = "flowchart LR\nsubgraph G\n A\nend\nG --> B\nA ~~~ C\n";
        const string expected = "flowchart LR\nsubgraph G\n A\nend\nB\nA ~~~ C\n";

        Removed(source, "G").ShouldBe(expected);
    }

    [Fact]
    public void TryRemove_UnknownLinkMakesRequiredStyleReindexAmbiguous_ReturnsOriginal_INV103()
    {
        const string source = "flowchart LR\nsubgraph G\n A\nend\nG --> B\nA ~~~ C\nlinkStyle 0 stroke:red\n";

        Rejected(source, "G");
    }

    [Fact]
    public void TryRemove_UnknownLinkTouchingGroup_ReturnsOriginal_INV103()
    {
        const string source = "flowchart LR\nsubgraph G\n A\nend\nA ~~~ G\n";

        Rejected(source, "G");
    }

    [Theory]
    [InlineData("flowchart LR\nsubgraph G\n A\nend", "missing")]
    [InlineData("flowchart LR\nsubgraph G\n A", "G")]
    [InlineData("flowchart LR\nsubgraph Цех северный\nend\nsubgraph subGraph0\nend\nsubGraph0 --> A", "subGraph0")]
    public void TryRemove_UnknownInvalidOrAmbiguousGroup_ReturnsOriginal_INV103(
        string source,
        string groupId)
    {
        Rejected(source, groupId);
    }

    private static string Removed(string source, string groupId)
    {
        FlowchartGroupReferences.TryRemove(source, groupId, out var result).ShouldBeTrue();
        return result;
    }

    private static void Rejected(string source, string groupId)
    {
        FlowchartGroupReferences.TryRemove(source, groupId, out var result).ShouldBeFalse();
        result.ShouldBe(source);
    }
}
