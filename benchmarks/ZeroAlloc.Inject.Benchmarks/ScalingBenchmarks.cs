using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace ZeroAlloc.Inject.Benchmarks;

/// <summary>
/// Resolution cost against the number of registrations. Each size is a separate generated library
/// (see benchmarks/ScaleServices), so the container under test really holds that many services.
/// Resolves the first and the last registration, and a type no registration provides: the hybrid
/// container falls back to Microsoft DI for it, the standalone one answers null.
/// </summary>
[MemoryDiagnoser]
[SimpleJob]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory, BenchmarkLogicalGroupRule.ByParams)]
public class ScalingBenchmarks
{
    private IServiceProvider _msDi = null!;
    private IServiceProvider _container = null!;
    private IServiceProvider _standalone = null!;
    private Type _first = null!;
    private Type _last = null!;
    private Type _unknown = null!;

    [Params(50, 200, 500)]
    public int Registrations { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        switch (Registrations)
        {
            case 50:
                Use(ZeroAlloc.Inject.Scale50.ScaleEntry.Create());
                break;
            case 200:
                Use(ZeroAlloc.Inject.Scale200.ScaleEntry.Create());
                break;
            case 500:
                Use(ZeroAlloc.Inject.Scale500.ScaleEntry.Create());
                break;
            default:
                throw new InvalidOperationException($"No library for {Registrations} registrations.");
        }
    }

    private void Use((IServiceProvider MsDi, IServiceProvider Container, IServiceProvider Standalone, Type First, Type Last, Type Unknown) app)
    {
        _msDi = app.MsDi;
        _container = app.Container;
        _standalone = app.Standalone;
        _first = app.First;
        _last = app.Last;
        _unknown = app.Unknown;
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        (_msDi as IDisposable)?.Dispose();
        (_container as IDisposable)?.Dispose();
        (_standalone as IDisposable)?.Dispose();
    }

    [Benchmark(Baseline = true, Description = "MS DI: first registration")]
    [BenchmarkCategory("First")]
    public object? MsDi_First() => _msDi.GetService(_first);

    [Benchmark(Description = "ZeroAlloc.Inject Container: first registration")]
    [BenchmarkCategory("First")]
    public object? Container_First() => _container.GetService(_first);

    [Benchmark(Description = "Standalone: first registration")]
    [BenchmarkCategory("First")]
    public object? Standalone_First() => _standalone.GetService(_first);

    [Benchmark(Baseline = true, Description = "MS DI: last registration")]
    [BenchmarkCategory("Last")]
    public object? MsDi_Last() => _msDi.GetService(_last);

    [Benchmark(Description = "ZeroAlloc.Inject Container: last registration")]
    [BenchmarkCategory("Last")]
    public object? Container_Last() => _container.GetService(_last);

    [Benchmark(Description = "Standalone: last registration")]
    [BenchmarkCategory("Last")]
    public object? Standalone_Last() => _standalone.GetService(_last);

    [Benchmark(Baseline = true, Description = "MS DI: unregistered type")]
    [BenchmarkCategory("Unknown")]
    public object? MsDi_Unknown() => _msDi.GetService(_unknown);

    [Benchmark(Description = "ZeroAlloc.Inject Container: unregistered type (fallback)")]
    [BenchmarkCategory("Unknown")]
    public object? Container_Unknown() => _container.GetService(_unknown);

    [Benchmark(Description = "Standalone: unregistered type")]
    [BenchmarkCategory("Unknown")]
    public object? Standalone_Unknown() => _standalone.GetService(_unknown);
}
