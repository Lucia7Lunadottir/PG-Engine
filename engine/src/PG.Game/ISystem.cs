namespace PG;

/// <summary>Одна система. Такие классы пишет генератор кода, а не человек.</summary>
public interface ISystem
{
    string Name { get; }
    int Order { get; }
    void Start(World world);
    void Run();
}
