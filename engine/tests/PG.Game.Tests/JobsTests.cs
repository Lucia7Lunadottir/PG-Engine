using System.Collections.Concurrent;
using Friflo.Engine.ECS;
using Xunit;

namespace PG.Game.Tests;

public sealed class JobsTests
{
    private struct Square(int[] to) : IJobFor
    {
        public readonly void Execute(int index) => to[index] = index * index;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(33)]
    [InlineData(10_000)]
    public void EveryIndexIsDoneOnce(int count)
    {
        var (seen, squares) = (new int[count], new int[count]);
        Jobs.For(count, i => Interlocked.Increment(ref seen[i]));
        Jobs.For(count, new Square(squares), 7);
        Assert.All(seen, n => Assert.Equal(1, n));
        Assert.Equal(Enumerable.Range(0, count).Select(i => i * i), squares);
    }

    [Fact]
    public void HeavyChunkUsesSeveralThreads()
    {
        // то же, что пишет генератор для [Heavy]: двести объектов делят между собой несколько ядер
        using var runner = new ParallelJobRunner(Math.Max(2, Jobs.Threads));
        var store = new EntityStore { JobRunner = runner };
        for (int i = 0; i < 200; i++) store.CreateEntity(new Transform());
        int Threads(int? chunk)
        {
            var ids = new ConcurrentDictionary<int, byte>();
            var job = store.Query<Transform>().ForEach((places, _) =>
            {
                ids[Environment.CurrentManagedThreadId] = 0;
                Thread.Sleep(20);
            });
            if (chunk is { } c) job.MinParallelChunkLength = c;
            job.RunParallel();
            return ids.Count;
        }
        Assert.Equal(1, Threads(null));         // лёгкую работу раздавать не стоит
        Assert.True(Threads(8) > 1);
    }
}
