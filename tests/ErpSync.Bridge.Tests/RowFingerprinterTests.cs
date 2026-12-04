using ErpSync.Bridge.Fingerprinting;
using ErpSync.Bridge.Reading;

namespace ErpSync.Bridge.Tests;

public class RowFingerprinterTests
{
    private static ErpRow Row(params (string Column, object? Value)[] values) =>
        new("HDW-10042", values.ToDictionary(v => v.Column, v => v.Value));

    [Fact]
    public void Same_contents_give_the_same_fingerprint()
    {
        var a = Row(("ItemCode", "HDW-10042"), ("ListPrice", 12.5000m), ("Status", "A"));
        var b = Row(("ItemCode", "HDW-10042"), ("ListPrice", 12.5000m), ("Status", "A"));

        Assert.Equal(RowFingerprinter.Compute(a), RowFingerprinter.Compute(b));
    }

    [Fact]
    public void Column_order_does_not_matter()
    {
        var a = Row(("ItemCode", "HDW-10042"), ("Status", "A"));
        var b = Row(("Status", "A"), ("ItemCode", "HDW-10042"));

        Assert.Equal(RowFingerprinter.Compute(a), RowFingerprinter.Compute(b));
    }

    [Fact]
    public void Changing_a_value_changes_the_fingerprint()
    {
        var before = Row(("ItemCode", "HDW-10042"), ("QuantityOnHand", 10.000m));
        var after = Row(("ItemCode", "HDW-10042"), ("QuantityOnHand", 9.000m));

        Assert.NotEqual(RowFingerprinter.Compute(before), RowFingerprinter.Compute(after));
    }

    [Fact]
    public void Null_and_empty_text_are_different()
    {
        var withNull = Row(("ItemCode", "HDW-10042"), ("Brand", null));
        var withEmpty = Row(("ItemCode", "HDW-10042"), ("Brand", ""));

        Assert.NotEqual(RowFingerprinter.Compute(withNull), RowFingerprinter.Compute(withEmpty));
    }

    [Fact]
    public void Values_cannot_run_into_each_other()
    {
        var a = Row(("Brand", "AB"), ("Category", "C"));
        var b = Row(("Brand", "A"), ("Category", "BC"));

        Assert.NotEqual(RowFingerprinter.Compute(a), RowFingerprinter.Compute(b));
    }

    [Fact]
    public void Fingerprint_is_64_hex_characters()
    {
        var fingerprint = RowFingerprinter.Compute(Row(("ItemCode", "HDW-10042")));

        Assert.Equal(64, fingerprint.Length);
        Assert.Matches("^[0-9A-F]+$", fingerprint);
    }
}
