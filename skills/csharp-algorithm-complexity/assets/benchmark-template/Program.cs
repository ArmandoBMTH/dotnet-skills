using BenchmarkDotNet.Running;

// Usage:
//   dotnet run -c Release -- --filter '*'
//   dotnet run -c Release -- --filter '*' --job dry     (quick validation)
BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
