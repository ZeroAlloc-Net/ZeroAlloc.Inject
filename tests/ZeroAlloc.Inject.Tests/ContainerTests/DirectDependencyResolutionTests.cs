using Microsoft.Extensions.DependencyInjection;

namespace ZeroAlloc.Inject.Tests.ContainerTests;

/// <summary>
/// A dependency the generator owns is resolved by a direct call. It must keep the instances, the
/// lifetimes, last-wins and the disposal tracking that resolving it through GetService gave.
/// </summary>
public class DirectDependencyResolutionTests
{
    private const string Source = """
        using System;
        using ZeroAlloc.Inject;
        namespace TestApp;

        public interface ICache { }
        [Singleton]
        public class Cache : ICache { }

        public interface IClock { }
        [Transient(AllowMultiple = true)]
        public class FirstClock : IClock { }
        [Transient(AllowMultiple = true)]
        public class LastClock : IClock { }

        public interface IHandle { }
        [Transient]
        public class Handle : IHandle, IDisposable
        {
            public bool Disposed;
            public void Dispose() => Disposed = true;
        }

        public interface IDb { }
        [Scoped]
        public class Db : IDb, IDisposable
        {
            public bool Disposed;
            public void Dispose() => Disposed = true;
        }

        public interface IConsumer { }
        [Scoped]
        public class Consumer : IConsumer
        {
            public Consumer(ICache cache, IClock clock, IHandle handle, IDb db)
            {
                Cache = cache; Clock = clock; Handle = handle; Db = db;
            }
            public ICache Cache { get; }
            public IClock Clock { get; }
            public IHandle Handle { get; }
            public IDb Db { get; }
        }

        public interface IHolder { }
        [Singleton]
        public class Holder : IHolder
        {
            public Holder(ICache cache, IHandle handle) { Cache = cache; Handle = handle; }
            public ICache Cache { get; }
            public IHandle Handle { get; }
        }

        public interface IMissing { }
        public interface IOptionalUser { }
        [Transient]
        public class OptionalUser : IOptionalUser
        {
            public OptionalUser(ICache cache, IMissing? optional = null) { Cache = cache; Optional = optional; }
            public ICache Cache { get; }
            public IMissing? Optional { get; }
        }
        """;

    private static readonly GeneratedApp App = GeneratedApp.Compile(Source);

    private static object Get(IServiceProvider provider, string typeName) =>
        provider.GetService(App.Type(typeName))!;

    private static object Prop(object instance, string name) =>
        instance.GetType().GetProperty(name)!.GetValue(instance)!;

    public static TheoryData<bool> Modes => new() { true, false };

    private IServiceProvider Build(bool hybrid) => hybrid ? App.BuildHybrid() : App.BuildStandalone();

    [Theory]
    [MemberData(nameof(Modes))]
    public void Dependencies_AreTheSameInstancesAsResolvingThemDirectly(bool hybrid)
    {
        var provider = Build(hybrid);
        using var scope = ((IServiceScopeFactory)provider).CreateScope();

        var consumer = Get(scope.ServiceProvider, "IConsumer");

        Assert.Same(Get(provider, "ICache"), Prop(consumer, "Cache"));
        Assert.Same(Get(scope.ServiceProvider, "ICache"), Prop(consumer, "Cache"));
        Assert.Same(Get(scope.ServiceProvider, "IDb"), Prop(consumer, "Db"));
        Assert.Same(consumer, Get(scope.ServiceProvider, "IConsumer"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Dependency_UsesTheLastRegistration(bool hybrid)
    {
        var provider = Build(hybrid);
        using var scope = ((IServiceScopeFactory)provider).CreateScope();

        var consumer = Get(scope.ServiceProvider, "IConsumer");

        Assert.IsType(App.Type("LastClock"), Prop(consumer, "Clock"));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TransientDependency_IsNewPerResolveAndDisposedWithItsScope(bool hybrid)
    {
        var provider = Build(hybrid);
        object handle, db;
        using (var scope = ((IServiceScopeFactory)provider).CreateScope())
        {
            var first = Get(scope.ServiceProvider, "IConsumer");
            handle = Prop(first, "Handle");
            db = Prop(first, "Db");
            Assert.NotSame(handle, Get(scope.ServiceProvider, "IHandle"));
            Assert.False((bool)handle.GetType().GetField("Disposed")!.GetValue(handle)!);
        }

        Assert.True((bool)handle.GetType().GetField("Disposed")!.GetValue(handle)!);
        Assert.True((bool)db.GetType().GetField("Disposed")!.GetValue(db)!);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TransientDependencyOfASingleton_IsDisposedWithTheRoot(bool hybrid)
    {
        var provider = Build(hybrid);
        var holder = Get(provider, "IHolder");
        var handle = Prop(holder, "Handle");
        Assert.Same(Get(provider, "ICache"), Prop(holder, "Cache"));
        Assert.False((bool)handle.GetType().GetField("Disposed")!.GetValue(handle)!);

        ((IDisposable)provider).Dispose();

        Assert.True((bool)handle.GetType().GetField("Disposed")!.GetValue(handle)!);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void OptionalDependency_WithNoRegistration_StaysNull(bool hybrid)
    {
        var provider = Build(hybrid);

        var user = Get(provider, "IOptionalUser");

        Assert.Same(Get(provider, "ICache"), Prop(user, "Cache"));
        Assert.Null(user.GetType().GetProperty("Optional")!.GetValue(user));
    }

    [Fact]
    public void Hybrid_ServiceOnlyTheFallbackKnows_StillResolves()
    {
        var provider = App.BuildHybrid(after: s => s.AddSingleton<FallbackOnly>());

        Assert.NotNull(provider.GetService(typeof(FallbackOnly)));
        Assert.Same(provider.GetService(typeof(FallbackOnly)), provider.GetService(typeof(FallbackOnly)));
        Assert.NotNull(provider.GetService(App.Type("ICache")));
    }

    [Fact]
    public void Hybrid_ServiceOnlyTheFallbackKnows_ResolvesFromAScope()
    {
        var provider = App.BuildHybrid(after: s => s.AddScoped<FallbackOnly>());
        using var scope = ((IServiceScopeFactory)provider).CreateScope();

        var first = scope.ServiceProvider.GetService(typeof(FallbackOnly));
        Assert.IsType<FallbackOnly>(first);
        Assert.Same(first, scope.ServiceProvider.GetService(typeof(FallbackOnly)));
    }

    public sealed class FallbackOnly { }
}
