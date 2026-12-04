using ErpSync.Bridge.Detection;

namespace ErpSync.Bridge.Tests;

public class ChangeDetectorTests
{
    private static Dictionary<string, string> Fingerprints(params (string Key, string Hash)[] rows) =>
        rows.ToDictionary(r => r.Key, r => r.Hash);

    [Fact]
    public void New_key_is_an_insert()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(("A", "1")),
            Fingerprints(("A", "1"), ("B", "2")));

        Assert.Equal(new[] { new RowChange(ChangeKind.Insert, "B", "2") }, changes);
    }

    [Fact]
    public void Different_fingerprint_is_an_update()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(("A", "1")),
            Fingerprints(("A", "9")));

        Assert.Equal(new[] { new RowChange(ChangeKind.Update, "A", "9") }, changes);
    }

    [Fact]
    public void Missing_key_is_a_delete()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(("A", "1"), ("B", "2")),
            Fingerprints(("A", "1")));

        Assert.Equal(new[] { new RowChange(ChangeKind.Delete, "B", null) }, changes);
    }

    [Fact]
    public void Nothing_changed_gives_no_changes()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(("A", "1"), ("B", "2")),
            Fingerprints(("A", "1"), ("B", "2")));

        Assert.Empty(changes);
    }

    [Fact]
    public void First_run_makes_every_row_an_insert()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(),
            Fingerprints(("A", "1"), ("B", "2")));

        Assert.All(changes, c => Assert.Equal(ChangeKind.Insert, c.Kind));
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void Emptied_table_makes_every_row_a_delete()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(("A", "1"), ("B", "2")),
            Fingerprints());

        Assert.All(changes, c => Assert.Equal(ChangeKind.Delete, c.Kind));
        Assert.Equal(2, changes.Count);
    }

    [Fact]
    public void Empty_before_and_after_gives_no_changes()
    {
        Assert.Empty(ChangeDetector.Compare(Fingerprints(), Fingerprints()));
    }

    [Fact]
    public void Mixed_changes_come_out_sorted_by_key()
    {
        var changes = ChangeDetector.Compare(
            Fingerprints(("A", "1"), ("B", "2"), ("C", "3")),
            Fingerprints(("A", "1"), ("B", "X"), ("D", "4")));

        Assert.Equal(
            new[]
            {
                new RowChange(ChangeKind.Update, "B", "X"),
                new RowChange(ChangeKind.Delete, "C", null),
                new RowChange(ChangeKind.Insert, "D", "4"),
            },
            changes);
    }
}
