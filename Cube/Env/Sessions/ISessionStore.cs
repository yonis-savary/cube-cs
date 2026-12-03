namespace Cube.Env.Sessions;

public interface ISessionStore
{
    string? Read(string id);

    void Create(string id, string payload);

    bool Update(string id, string payload);

    void Destroy(string id);

    // A store doing no I/O keeps these defaults; a networked one answers them asynchronously
    Task<string?> ReadAsync(string id) => Task.FromResult(Read(id));

    Task CreateAsync(string id, string payload)
    {
        Create(id, payload);
        return Task.CompletedTask;
    }

    Task<bool> UpdateAsync(string id, string payload) => Task.FromResult(Update(id, payload));

    Task DestroyAsync(string id)
    {
        Destroy(id);
        return Task.CompletedTask;
    }
}
