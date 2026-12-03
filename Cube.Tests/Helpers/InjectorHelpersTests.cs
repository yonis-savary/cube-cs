using Cube.Tests.Core;
using static Cube.Helpers.InjectorHelpers;

namespace Cube.Tests.Helpers;

public class InjectorHelpersTests
{
    [Fact]
    public void InjectBuildsThroughTheAmbientInjector()
    {
        var engine = new Engine();

        Assert.Same(engine, Inject<Car>(engine).Engine);
    }
}
