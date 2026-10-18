namespace OpenEngine.Benchmarks;

/// <summary>Command line of the benchmark runner.</summary>
internal sealed class BenchOptions
{
    /// <summary>Measured samples per scenario; the median is reported.</summary>
    public int Samples { get; private init; } = 5;

    /// <summary>Target duration of one sample, in milliseconds.</summary>
    public double TargetSampleMs { get; private init; } = 200;

    /// <summary>Substring the scenario name must contain; null runs everything.</summary>
    public string? Filter { get; private init; }

    /// <summary>Writes the measured medians to <c>benchmarks/baseline.json</c>.</summary>
    public bool UpdateBaseline { get; private init; }

    /// <summary>Skips the baseline comparison and gates on absolute budgets only.</summary>
    public bool NoRegression { get; private init; }

    /// <summary>Path of a JSON report to write, relative to the current directory.</summary>
    public string? JsonPath { get; private init; }

    /// <summary>Prints the scenario list and exits.</summary>
    public bool List { get; private init; }

    /// <summary>Prints usage and exits.</summary>
    public bool Help { get; private init; }

    /// <summary>Parses the command line.</summary>
    /// <param name="args">Arguments after the executable name.</param>
    /// <returns>Parsed options.</returns>
    /// <exception cref="ArgumentException">An argument is unknown or has no value.</exception>
    public static BenchOptions Parse(string[] args)
    {
        var builder = new Builder();

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--samples":
                    builder.Samples = ReadInt(args, ref i);
                    break;
                case "--target-ms":
                    builder.TargetSampleMs = ReadDouble(args, ref i);
                    break;
                case "--filter":
                    builder.Filter = ReadValue(args, ref i);
                    break;
                case "--json":
                    builder.JsonPath = ReadValue(args, ref i);
                    break;
                case "--update-baseline":
                    builder.UpdateBaseline = true;
                    break;
                case "--no-regression":
                    builder.NoRegression = true;
                    break;
                case "--list":
                    builder.List = true;
                    break;
                case "--help" or "-h":
                    builder.Help = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown argument '{args[i]}'. Use --help to see the options.");
            }
        }

        return builder.Build();
    }

    /// <summary>Prints the usage to the given writer.</summary>
    /// <param name="output">Destination, usually standard error.</param>
    public static void PrintUsage(TextWriter output)
    {
        output.WriteLine("Usage: Engine.Benchmarks [options]");
        output.WriteLine();
        output.WriteLine("  --samples N          measured samples per scenario (default 5)");
        output.WriteLine("  --target-ms N        target duration of one sample (default 200)");
        output.WriteLine("  --filter TEXT        run only scenarios whose name contains TEXT");
        output.WriteLine("  --update-baseline    rewrite benchmarks/baseline.json with the measured medians");
        output.WriteLine("  --no-regression      gate on absolute budgets only, ignore the baseline");
        output.WriteLine("  --json PATH          write a JSON report to PATH");
        output.WriteLine("  --list               list scenarios and exit");
        output.WriteLine("  --help               show this text");
        output.WriteLine();
        output.WriteLine("Exit codes: 0 all gates passed, 1 a budget or regression gate failed, 2 bad arguments.");
    }

    private static string ReadValue(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Argument '{args[index]}' needs a value.");
        }

        return args[++index];
    }

    private static int ReadInt(string[] args, ref int index)
    {
        var text = ReadValue(args, ref index);
        if (!int.TryParse(text, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var value) || value <= 0)
        {
            throw new ArgumentException($"'{text}' is not a positive integer.");
        }

        return value;
    }

    private static double ReadDouble(string[] args, ref int index)
    {
        var text = ReadValue(args, ref index);
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) || value <= 0)
        {
            throw new ArgumentException($"'{text}' is not a positive number.");
        }

        return value;
    }

    private sealed class Builder
    {
        public int Samples { get; set; } = 5;

        public double TargetSampleMs { get; set; } = 200;

        public string? Filter { get; set; }

        public bool UpdateBaseline { get; set; }

        public bool NoRegression { get; set; }

        public string? JsonPath { get; set; }

        public bool List { get; set; }

        public bool Help { get; set; }

        public BenchOptions Build() => new()
        {
            Samples = Samples,
            TargetSampleMs = TargetSampleMs,
            Filter = Filter,
            UpdateBaseline = UpdateBaseline,
            NoRegression = NoRegression,
            JsonPath = JsonPath,
            List = List,
            Help = Help,
        };
    }
}
