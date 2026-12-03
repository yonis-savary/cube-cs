using Cube.Core;

namespace Cube.Helpers;

public static class InjectorHelpers
{
    public static T Inject<T>(params object?[] arguments) => Injector.Instance.Instanciate<T>(arguments);
}
