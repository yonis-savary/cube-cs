namespace Cube.Core;

public interface IHasDefaultInstance<TSelf> where TSelf : Component<TSelf>, IHasDefaultInstance<TSelf>
{
    static abstract TSelf GetDefaultInstance();
}
