namespace BunnyTail.TextResource.Generator;

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;

using BunnyTail.TextResource.Generator.Models;

using Microsoft.CodeAnalysis;

using SourceGenerateHelper;

[Generator]
public sealed class TextResourceGenerator : IIncrementalGenerator
{
    // ------------------------------------------------------------
    // Initialize
    // ------------------------------------------------------------

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var options = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => TextResourceModelBuilder.BuildOptions(provider.GlobalOptions));

        context.RegisterSourceOutput(options.SelectMany(static (model, _) => model.Diagnostics), static (spc, info) => ReportDiagnostic(spc, info));

        var tables = context.AdditionalTextsProvider
            .SelectMany(static (file, token) => SelectFile(file, token))
            .Combine(options)
            .Select(static (pair, _) => TextResourceModelBuilder.BuildTable(pair.Left, pair.Right));

        var duplicates = tables
            .SelectMany(static (result, _) => SelectFullName(result))
            .Collect()
            .Select(static (names, _) => TextResourceModelBuilder.FindDuplicates(names));

        var targets = tables.Combine(duplicates);
        context.RegisterSourceOutput(targets.SelectMany(static (pair, _) => SelectDiagnostics(pair.Left, pair.Right)), static (spc, info) => ReportDiagnostic(spc, info));
        context.RegisterSourceOutput(targets.SelectMany(static (pair, _) => SelectTable(pair.Left, pair.Right)), static (spc, table) => Execute(spc, table));
    }

    // ------------------------------------------------------------
    // Generator
    // ------------------------------------------------------------

    private static ImmutableArray<TextFileModel> SelectFile(AdditionalText file, CancellationToken token) =>
        file.Path.EndsWith(TextResourceModelBuilder.FileExtension, StringComparison.OrdinalIgnoreCase)
            ? [new TextFileModel(file.Path, file.GetText(token)?.ToString())]
            : [];

    private static ImmutableArray<string> SelectFullName(Result<TableModel> result) =>
        result.HasValue ? [result.Value.FullName] : [];

    private static bool IsDuplicate(TableModel table, EquatableArray<string> duplicates) =>
        (duplicates.Count > 0) && duplicates.Contains(table.FullName, StringComparer.OrdinalIgnoreCase);

    private static ImmutableArray<DiagnosticInfo> SelectDiagnostics(Result<TableModel> result, EquatableArray<string> duplicates) =>
        result.HasValue && IsDuplicate(result.Value, duplicates)
            ? [.. result.Diagnostics, new DiagnosticInfo(Diagnostics.InvalidClassName, TextResourceModelBuilder.CreateFileLocation(result.Value.Path), result.Value.ClassName)]
            : ImmutableArray.Create<DiagnosticInfo>(result.Diagnostics);

    private static void ReportDiagnostic(SourceProductionContext context, DiagnosticInfo diagnostic) =>
        context.ReportDiagnostic(diagnostic.ToDiagnostic(null));

    private static ImmutableArray<TableModel> SelectTable(Result<TableModel> result, EquatableArray<string> duplicates) =>
        result.HasValue && !IsDuplicate(result.Value, duplicates) ? [result.Value] : [];

    private static void Execute(SourceProductionContext context, TableModel table)
    {
        using var builder = TextResourceSourceBuilder.Build(table);
        context.AddSource(HintNameBuilder.Build(table.Namespace, table.ClassName), builder);
    }
}
