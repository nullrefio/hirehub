using Nullref.HireHub.Services.Core.Features.Export.Utilities;
using Nullref.HireHub.Services.Core.Features.Hotlist.Models;
using Nullref.HireHub.Services.Core.Features.Hotlist.Utilities;

namespace Nullref.HireHub.Services.Core.Tests.Features.Hotlist;

/// <summary>Chunk 59b: the pure rules of hotlists: the exactly-one-target rule, name cleaning, the reorder arithmetic and the export file-name slug.</summary>
public class HotlistRulesTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, true, true, false)]
    public void HasExactlyOneTarget_IsTrueOnlyWhenOneOfTheThreeIsSet(bool candidate, bool job, bool contact, bool expected)
    {
        var result = HotlistRules.HasExactlyOneTarget(candidate ? Guid.NewGuid() : null, job ? Guid.NewGuid() : null, contact ? Guid.NewGuid() : null);

        Assert.Equal(expected, result);
        Assert.Equal(expected, HotlistRules.KindOf(candidate ? Guid.NewGuid() : null, job ? Guid.NewGuid() : null, contact ? Guid.NewGuid() : null) != null);
    }

    [Fact]
    public void KindOf_NamesTheKindOfTheOneTarget()
    {
        Assert.Equal(HotlistItemKindConstants.Candidate, HotlistRules.KindOf(Guid.NewGuid(), null, null));
        Assert.Equal(HotlistItemKindConstants.Job, HotlistRules.KindOf(null, Guid.NewGuid(), null));
        Assert.Equal(HotlistItemKindConstants.ClientContact, HotlistRules.KindOf(null, null, Guid.NewGuid()));
        Assert.Null(HotlistRules.KindOf(null, null, null));
    }

    [Theory]
    [InlineData("  hello  ", "hello")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Clean_TrimsAndTurnsBlankIntoNull(string? input, string? expected) => Assert.Equal(expected, HotlistRules.Clean(input));

    private static HashSet<Guid> Set(params Guid[] ids) => [.. ids];

    [Fact]
    public void Move_Top_PutsTheChosenFirst_KeepingTheirOrder()
    {
        var result = HotlistRules.Move([A, B, C], Set(C, B), Set(A, B, C), HotlistMoveDirectionConstants.Top);

        Assert.Equal([B, C, A], result);
    }

    [Fact]
    public void Move_Bottom_PutsTheChosenLast_KeepingTheirOrder()
    {
        var result = HotlistRules.Move([A, B, C], Set(A, B), Set(A, B, C), HotlistMoveDirectionConstants.Bottom);

        Assert.Equal([C, A, B], result);
    }

    [Fact]
    public void Move_Up_SwapsWithTheNeighbourAbove_AndTheFirstEntryStaysPut()
    {
        Assert.Equal([B, A, C], HotlistRules.Move([A, B, C], Set(B), Set(A, B, C), HotlistMoveDirectionConstants.Up));
        Assert.Equal([A, B, C], HotlistRules.Move([A, B, C], Set(A), Set(A, B, C), HotlistMoveDirectionConstants.Up));
    }

    [Fact]
    public void Move_Down_SwapsWithTheNeighbourBelow_AndTheLastEntryStaysPut()
    {
        Assert.Equal([A, C, B], HotlistRules.Move([A, B, C], Set(B), Set(A, B, C), HotlistMoveDirectionConstants.Down));
        Assert.Equal([A, B, C], HotlistRules.Move([A, B, C], Set(C), Set(A, B, C), HotlistMoveDirectionConstants.Down));
    }

    [Fact]
    public void Move_UpAndDown_MoveAdjacentChosenEntriesTogether()
    {
        var d = Guid.NewGuid();

        Assert.Equal([B, C, A, d], HotlistRules.Move([A, B, C, d], Set(B, C), Set(A, B, C, d), HotlistMoveDirectionConstants.Up));
        Assert.Equal([A, d, B, C], HotlistRules.Move([A, B, C, d], Set(B, C), Set(A, B, C, d), HotlistMoveDirectionConstants.Down));
    }

    [Fact]
    public void Move_JumpsOverEntriesTheCallerCannotSee_SoTheMoveIsNeverInvisible()
    {
        var hidden = Guid.NewGuid();

        // A, hidden, B: moving B up goes above A (the visible neighbour), past the hidden entry.
        Assert.Equal([B, A, hidden], HotlistRules.Move([A, hidden, B], Set(B), Set(A, B), HotlistMoveDirectionConstants.Up));
        Assert.Equal([hidden, A, B], HotlistRules.Move([B, hidden, A], Set(B), Set(A, B), HotlistMoveDirectionConstants.Down));
    }

    [Fact]
    public void Move_IgnoresEntriesThatAreNotInTheList()
    {
        Assert.Equal([A, B], HotlistRules.Move([A, B], Set(Guid.NewGuid()), Set(A, B), HotlistMoveDirectionConstants.Top));
    }

    [Theory]
    [InlineData("Hot ICU RNs - available Nov", "hot-icu-rns-available-nov")]
    [InlineData("  ER / Trauma  ", "er-trauma")]
    [InlineData("!!!", "list")]
    [InlineData("", "list")]
    public void Slug_IsLowerCaseLettersAndDigitsWithSingleDashes(string name, string expected) => Assert.Equal(expected, ListCsv.Slug(name));

    [Fact]
    public void Slug_IsAtMostFortyCharacters_WithoutATrailingDash()
    {
        var slug = ListCsv.Slug(new string('a', 39) + " bbbbbb");

        Assert.True(slug.Length <= 40);
        Assert.False(slug.EndsWith('-'));
    }
}
