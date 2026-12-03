using Cube.Cli;

namespace Cube.Tests.Cli;

public sealed class ArgsTests
{
    [Fact]
    public void ReadsValuesAndOptions()
    {
        var args = Args.FromArgv(["CreateCourier", "-v", "--steps=3", "--tag", "a", "b", "--", "--raw", "-x"]);

        Assert.Equal(["CreateCourier", "--raw", "-x"], args.GetValues());
        Assert.True(args.Has("v"));
        Assert.True(args.Has(null, "steps"));
        Assert.False(args.Has("s", "skip-generation"));
        Assert.Equal("3", args.GetValue(null, "steps"));
        Assert.Equal(["a", "b"], args.GetValues("t", "tag"));
        Assert.Empty(args.GetValues("v"));
        Assert.Equal("1", args.GetValue(null, "missing", "1"));
    }

    [Fact]
    public void MergesTheShortAndTheLongForm()
    {
        var args = Args.FromArgv(["-d", "App/Models", "--directory", "Modules/Models"]);

        Assert.Equal(["App/Models", "Modules/Models"], args.GetValues("d", "directory"));
        Assert.Equal(["App/Models", "Modules/Models"], args.GetValues("-d", "--directory"));
    }

    [Fact]
    public void ADashAloneIsAValue()
    {
        Assert.Equal(["-"], Args.FromArgv(["-"]).GetValues());
    }

    [Fact]
    public void WritesItselfBack()
    {
        Assert.Equal("CreateCourier --steps 3", Args.FromArgv(["CreateCourier", "--steps=3"]).ToString());
    }
}
