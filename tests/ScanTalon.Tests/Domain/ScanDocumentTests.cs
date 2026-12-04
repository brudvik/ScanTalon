using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Domain;

/// <summary>
/// Covers the page rules of the <see cref="ScanDocument"/> aggregate, above all manual duplex on a simplex
/// feeder: the fronts are scanned first, the stack is turned over and the backs are scanned in reverse
/// order, and the document interleaves them again.
/// </summary>
/// <remarks>
/// Many feeders are simplex, so this merge is how two-sided documents are made;
/// getting the order wrong would silently scramble documents, hence the many edge cases.
/// </remarks>
public class ScanDocumentTests
{
    /// <summary>A 300 dpi page whose image path is <paramref name="name"/>, so the order is easy to assert.</summary>
    private static ScannedPage Page(string name) => new(Guid.NewGuid(), name, 300);

    /// <summary>The document's pages, as their names, in order.</summary>
    private static string[] Order(ScanDocument document) => document.Pages.Select(p => p.ImagePath).ToArray();

    /// <summary>A new document that has started duplex and received the given fronts, waiting for the backs.</summary>
    private static ScanDocument WithFronts(params string[] fronts)
    {
        var document = new ScanDocument();
        document.StartDuplexFronts();
        foreach (var front in fronts) document.AddDuplexFront(Page(front));
        return document;
    }

    [Fact]
    public void Backs_from_a_turned_stack_are_merged_after_their_fronts()
    {
        var document = WithFronts("1F", "2F", "3F");

        // The turned stack is scanned from the last sheet: 3B, 2B, 1B.
        var warning = document.MergeDuplexBacks([Page("3B"), Page("2B"), Page("1B")]);

        Assert.Null(warning);
        Assert.Equal(["1F", "1B", "2F", "2B", "3F", "3B"], Order(document));
        Assert.False(document.IsAwaitingDuplexBacks);
    }

    [Fact]
    public void Duplex_pages_follow_pages_already_in_the_document()
    {
        var document = new ScanDocument();
        document.Add(Page("cover"));
        document.StartDuplexFronts();
        document.AddDuplexFront(Page("1F"));
        document.AddDuplexFront(Page("2F"));

        document.MergeDuplexBacks([Page("2B"), Page("1B")]);

        Assert.Equal(["cover", "1F", "1B", "2F", "2B"], Order(document));
    }

    [Fact]
    public void Backs_can_be_turned_upside_down()
    {
        var document = WithFronts("1F");
        var back = Page("1B");

        document.MergeDuplexBacks([back], rotateBacks180: true);

        Assert.Equal(180, back.Rotation);
    }

    [Fact]
    public void Unequal_counts_keep_every_page_and_warn()
    {
        var document = WithFronts("1F", "2F", "3F");

        // One back missing (e.g. a sheet did not feed): nothing may be lost, and the user is told.
        var warning = document.MergeDuplexBacks([Page("3B"), Page("2B")]);

        Assert.Equal(new DuplexMismatch(Fronts: 3, Backs: 2), warning);
        Assert.Equal(5, document.Pages.Count);
    }

    [Fact]
    public void Backs_without_fronts_are_refused()
    {
        var document = new ScanDocument();

        Assert.Equal(ErrorCode.ScanFrontsFirst, Assert.Throws<DomainException>(() => document.MergeDuplexBacks([Page("1B")])).Code);
    }

    [Fact]
    public void Deleted_front_is_skipped_when_merging()
    {
        var document = WithFronts("1F", "2F");
        // The user deleted the first front before scanning the backs; the remaining back pairs with the remaining front.
        document.Remove(document.Pages[0].Id);

        document.MergeDuplexBacks([Page("2B")]);

        Assert.Equal(["2F", "2B"], Order(document));
    }

    [Fact]
    public void Move_and_rotate()
    {
        var document = new ScanDocument();
        var a = Page("a");
        var b = Page("b");
        var c = Page("c");
        document.Add(a);
        document.Add(b);
        document.Add(c);

        document.Move(c.Id, 0);
        // Two quarter turns counter-clockwise: the rotation wraps around to 180.
        document.Rotate(a.Id, -90);
        document.Rotate(a.Id, -90);

        Assert.Equal(["c", "a", "b"], Order(document));
        Assert.Equal(180, a.Rotation);
        Assert.Equal(ErrorCode.RotationNotRightAngle, Assert.Throws<DomainException>(() => document.Rotate(a.Id, 45)).Code);
    }
}
