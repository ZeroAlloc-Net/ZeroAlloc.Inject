using Microsoft.Extensions.DependencyInjection;
using ZeroAlloc.TestHelpers;

namespace ZeroAlloc.Inject.Tests.ContainerTests;

/// <summary>
/// Exact allocation figures of the generated containers: what a transient costs with 0, 1 and 2
/// dependencies, what a scope costs, and what a singleton costs when a scope resolves it. Each
/// budget is the whole figure, not a ceiling, so a regression and an improvement both fail until
/// the figure and its comment are updated.
/// </summary>
public class DependencyResolutionAllocationTests
{
    private const int Iterations = 1000;

    private const string Source = """
        using ZeroAlloc.Inject;
        namespace TestApp;
        public interface ISimple { }
        [Transient]
        public class Simple : ISimple { }
        public interface ICache { }
        [Singleton]
        public class Cache : ICache { }
        public interface IWithDep { }
        [Transient]
        public class WithDep : IWithDep
        {
            private readonly ISimple _simple;
            public WithDep(ISimple simple) { _simple = simple; }
        }
        public interface IWithTwoDeps { }
        [Transient]
        public class WithTwoDeps : IWithTwoDeps
        {
            private readonly ISimple _simple;
            private readonly IWithDep _withDep;
            public WithTwoDeps(ISimple simple, IWithDep withDep) { _simple = simple; _withDep = withDep; }
        }
        public interface IDbContext { }
        [Scoped]
        public class DbContext : IDbContext { }
        public interface IUnitOfWork { }
        [Scoped]
        public class UnitOfWork : IUnitOfWork { public UnitOfWork(IDbContext db, ICache cache) { } }
        public interface IRepo { }
        [Singleton]
        public class Repo : IRepo { public Repo(ICache cache) { } }
        """;

    // One scoped service, as the benchmark project registers, so a scope holds one scoped field.
    private const string OneScopedSource = """
        using ZeroAlloc.Inject;
        namespace TestApp;
        public interface IScopedService { }
        [Scoped]
        public class ScopedService : IScopedService { }
        """;

    private static readonly GeneratedApp App = GeneratedApp.Compile(Source);
    private static readonly GeneratedApp OneScopedApp = GeneratedApp.Compile(OneScopedSource);

    private static long Bytes(Action action) => AllocationGate.MeasureBytesPerCall(Iterations, action);

    [Fact]
    public void Hybrid_Transient_NoDeps_Allocation()
    {
        var provider = App.BuildHybrid();
        var type = App.Type("ISimple");
        Assert.NotNull(provider.GetService(type));

        // One Simple instance: 24 B (header, method table, padded to 8).
        Assert.Equal(24, Bytes(() => provider.GetService(type)));
    }

    [Fact]
    public void Hybrid_Transient_OneDep_Allocation()
    {
        var provider = App.BuildHybrid();
        var type = App.Type("IWithDep");
        Assert.NotNull(provider.GetService(type));

        // Two instances of 24 B: WithDep and its transient Simple. The dependency is a direct call, not a GetService, which allocates nothing itself.
        Assert.Equal(48, Bytes(() => provider.GetService(type)));
    }

    [Fact]
    public void Hybrid_Transient_TwoDeps_Allocation()
    {
        var provider = App.BuildHybrid();
        var type = App.Type("IWithTwoDeps");
        Assert.NotNull(provider.GetService(type));

        // The benchmark's graph: WithTwoDeps 32 B, its Simple 24 B, its WithDep 24 B and that one's Simple 24 B.
        Assert.Equal(104, Bytes(() => provider.GetService(type)));
    }

    [Fact]
    public void Standalone_Transient_NoDeps_Allocation()
    {
        var provider = App.BuildStandalone();
        var type = App.Type("ISimple");
        Assert.NotNull(provider.GetService(type));

        // One Simple instance: 24 B.
        Assert.Equal(24, Bytes(() => provider.GetService(type)));
    }

    [Fact]
    public void Standalone_Transient_OneDep_Allocation()
    {
        var provider = App.BuildStandalone();
        var type = App.Type("IWithDep");
        Assert.NotNull(provider.GetService(type));

        // Two instances of 24 B: WithDep and its transient Simple.
        Assert.Equal(48, Bytes(() => provider.GetService(type)));
    }

    [Fact]
    public void Standalone_Transient_TwoDeps_Allocation()
    {
        var provider = App.BuildStandalone();
        var type = App.Type("IWithTwoDeps");
        Assert.NotNull(provider.GetService(type));

        // The benchmark's graph: WithTwoDeps 32 B, its Simple 24 B, its WithDep 24 B and that one's Simple 24 B.
        Assert.Equal(104, Bytes(() => provider.GetService(type)));
    }

    [Fact]
    public void Hybrid_CreateScopeAndDispose_Allocation()
    {
        var provider = OneScopedApp.BuildHybrid();
        var factory = (IServiceScopeFactory)provider;
        factory.CreateScope().Dispose();

        // The generated Scope object only: 64 B, its header, the references and flags the base scope holds, and the one scoped field. No lock object, no list.
        Assert.Equal(64, Bytes(() => factory.CreateScope().Dispose()));
    }

    [Fact]
    public void Standalone_CreateScopeAndDispose_Allocation()
    {
        var provider = OneScopedApp.BuildStandalone();
        var factory = (IServiceScopeFactory)provider;
        factory.CreateScope().Dispose();

        // The generated Scope object only: 64 B, its header, the references and flags the base scope holds, and the one scoped field. No lock object, no list.
        Assert.Equal(64, Bytes(() => factory.CreateScope().Dispose()));
    }

    [Fact]
    public void Hybrid_SingletonFromScope_IsZeroAlloc()
    {
        var provider = App.BuildHybrid();
        var cache = App.Type("ICache");
        using var scope = ((IServiceScopeFactory)provider).CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetService(cache));

        // 0 B: the scope calls the root's singleton accessor, a field read, and scans nothing twice.
        Assert.Equal(0, Bytes(() => scope.ServiceProvider.GetService(cache)));
    }

    [Fact]
    public void Standalone_SingletonFromScope_IsZeroAlloc()
    {
        var provider = App.BuildStandalone();
        var cache = App.Type("ICache");
        using var scope = ((IServiceScopeFactory)provider).CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetService(cache));

        // 0 B: the scope calls the root's singleton accessor, a field read, and scans nothing twice.
        Assert.Equal(0, Bytes(() => scope.ServiceProvider.GetService(cache)));
    }

    [Fact]
    public void Hybrid_FirstScopedResolve_Allocation()
    {
        var provider = App.BuildHybrid();
        var factory = (IServiceScopeFactory)provider;
        var db = App.Type("IDbContext");
        using (var warm = factory.CreateScope()) { warm.ServiceProvider.GetService(db); }

        // The 72 B Scope plus the 24 B DbContext it creates on first resolve.
        Assert.Equal(96, Bytes(() =>
        {
            using var scope = factory.CreateScope();
            scope.ServiceProvider.GetService(db);
        }));
    }

    [Fact]
    public void Standalone_FirstScopedResolve_Allocation()
    {
        var provider = App.BuildStandalone();
        var factory = (IServiceScopeFactory)provider;
        var db = App.Type("IDbContext");
        using (var warm = factory.CreateScope()) { warm.ServiceProvider.GetService(db); }

        // The 72 B Scope plus the 24 B DbContext it creates on first resolve.
        Assert.Equal(96, Bytes(() =>
        {
            using var scope = factory.CreateScope();
            scope.ServiceProvider.GetService(db);
        }));
    }

    [Fact]
    public void Hybrid_FirstScopedResolve_WithDeps_Allocation()
    {
        var provider = App.BuildHybrid();
        var factory = (IServiceScopeFactory)provider;
        var uow = App.Type("IUnitOfWork");
        using (var warm = factory.CreateScope()) { warm.ServiceProvider.GetService(uow); }

        // The 72 B Scope plus UnitOfWork and its scoped DbContext, 24 B each; the singleton Cache is a field read.
        Assert.Equal(120, Bytes(() =>
        {
            using var scope = factory.CreateScope();
            scope.ServiceProvider.GetService(uow);
        }));
    }

    [Fact]
    public void Standalone_FirstScopedResolve_WithDeps_Allocation()
    {
        var provider = App.BuildStandalone();
        var factory = (IServiceScopeFactory)provider;
        var uow = App.Type("IUnitOfWork");
        using (var warm = factory.CreateScope()) { warm.ServiceProvider.GetService(uow); }

        // The 72 B Scope plus UnitOfWork and its scoped DbContext, 24 B each; the singleton Cache is a field read.
        Assert.Equal(120, Bytes(() =>
        {
            using var scope = factory.CreateScope();
            scope.ServiceProvider.GetService(uow);
        }));
    }

    [Fact]
    public void Hybrid_UnknownService_FallsBackToMicrosoftDi()
    {
        var provider = App.BuildHybrid();
        // Behaviour pin for the dispatch: a type no registration provides still reaches the fallback.
        Assert.Null(provider.GetService(typeof(Uri)));
        Assert.NotNull(provider.GetService(App.Type("ICache")));
    }
}
