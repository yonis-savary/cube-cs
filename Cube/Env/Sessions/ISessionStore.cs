namespace Cube.Env.Sessions;

public interface ISessionStore
{
    string? Read(string id);

    void Create(string id, string payload);

    bool Update(string id, string payload);

    void Destroy(string id);
}
