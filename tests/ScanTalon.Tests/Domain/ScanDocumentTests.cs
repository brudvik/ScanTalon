using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Domain;

public class ScanDocumentTests
{
    private static ScannedPage Page(string name) => new(Guid.NewGuid(), name, 300);

    private static string[] Order(ScanDocument document) => document.Pages.Select(p => p.ImagePath).ToArray();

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

        var warning = document.MergeDuplexBacks([Page("3B"), Page("2B")]);

        Assert.NotNull(warning);
        Assert.Equal(5, document.Pages.Count);
    }

    [Fact]
    public void Backs_without_fronts_are_refused()
    {
        var document = new ScanDocument();

        Assert.Throws<DomainException>(() => document.MergeDuplexBacks([Page("1B")]));
    }

    [Fact]
    public void Deleted_front_is_skipped_when_merging()
    {
        var document = WithFronts("1F", "2F");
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
        document.Rotate(a.Id, -90);
        document.Rotate(a.Id, -90);

        Assert.Equal(["c", "a", "b"], Order(document));
        Assert.Equal(180, a.Rotation);
        Assert.Throws<DomainException>(() => document.Rotate(a.Id, 45));
    }
}
