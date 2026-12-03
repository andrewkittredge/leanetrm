if (args is ["--temporal"] or ["--temporal", _])
{
    TemporalBenchmark.Run(args.Length == 2 ? args[1] : null);
    return;
}
if (args is ["--monthly-swap"])
{
    MonthlySwapBenchmark.Run();
    return;
}
throw new ArgumentException("Use --temporal [output-path] or --monthly-swap.");
