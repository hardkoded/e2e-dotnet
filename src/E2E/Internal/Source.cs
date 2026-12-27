// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;

namespace E2E.Internal;

/// <summary>A position the report keeps: the file relative to the project root, with POSIX separators, and a one-based line and column.</summary>
internal sealed record SourceLocation(string File, int Line, int Column);

/// <summary>
/// Where in the project a stack unwound through (upstream's <c>internal/source.ts</c>). The step recorder names the test line each
/// step was called from, and the error serializer names the line a failure unwound through, so the two agree on what counts as the
/// user's line.
/// </summary>
internal static class Source
{
    // One open PDB per test assembly, for the hosts whose test attribute records no line.
    private static readonly ConditionalWeakTable<Assembly, Lazy<MetadataReaderProvider?>> s_symbols = [];

    /// <summary>
    /// The line that declares a test, from what the compiler told its attribute or registration (upstream's <c>captureSource</c>,
    /// <c>collect/registry.ts</c>). The compiler names no column, so it is 1. Null when nothing was recorded.
    /// </summary>
    public static SourceLocation? Declared(string? file, int line) =>
        string.IsNullOrEmpty(file) || line < 1 ? null : new SourceLocation(file, line, 1);

    /// <summary>
    /// The line that declares <paramref name="method"/>, from its assembly's portable PDB: the first line of its body, as .NET test
    /// explorers report a test (.NET-only: NUnit's <c>[Test]</c> records no line). Null without symbols.
    /// </summary>
    public static SourceLocation? OfMethod(MethodInfo method)
    {
        // An async method or an iterator keeps its lines on the state machine the compiler wrote.
        var body = method
            .GetCustomAttribute<StateMachineAttribute>()
            ?.StateMachineType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? method;
        try
        {
            var symbols = s_symbols
                .GetValue(body.Module.Assembly, static assembly => new Lazy<MetadataReaderProvider?>(() =>
                    SymbolsOf(assembly)
                ))
                .Value;
            if (symbols is null)
            {
                return null;
            }

            var reader = symbols.GetMetadataReader();
            var handle = (MethodDefinitionHandle)MetadataTokens.EntityHandle(body.MetadataToken);
            foreach (var point in reader.GetMethodDebugInformation(handle).GetSequencePoints())
            {
                if (!point.IsHidden)
                {
                    var file = reader.GetString(reader.GetDocument(point.Document).Name);
                    return new SourceLocation(file, point.StartLine, point.StartColumn);
                }
            }
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    // The provider reads the whole PDB at once, so the files are closed again here.
    private static MetadataReaderProvider? SymbolsOf(Assembly assembly)
    {
        if (assembly.Location is not { Length: > 0 } path || !File.Exists(path))
        {
            return null;
        }

        using var image = new PEReader(File.OpenRead(path));
        return image.TryOpenAssociatedPortablePdb(
            path,
            static pdb => File.Exists(pdb) ? new MemoryStream(File.ReadAllBytes(pdb)) : null,
            out var provider,
            out _
        )
            ? provider
            : null;
    }

    /// <summary>
    /// <paramref name="file"/> relative to <paramref name="projectRoot"/> with POSIX separators, or null when the file is not below the
    /// root: beside it, above it, on another drive, or the root itself.
    /// </summary>
    public static string? ProjectRelativePath(string projectRoot, string file)
    {
        var relative = Path.GetRelativePath(projectRoot, file);
        if (
            relative.Length == 0
            || relative == "."
            || relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative)
        )
        {
            return null;
        }

        return relative.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
    }

    /// <summary>
    /// The first frame of <paramref name="stack"/> inside the project and outside the runner: the line in the user's test file that
    /// the call or the failure went through. The runner's own frames never match, whatever path its symbols carry. Null without
    /// a project root, or when no frame names a project file.
    /// </summary>
    public static SourceLocation? Locate(StackTrace? stack, string? projectRoot)
    {
        if (stack is null || projectRoot is null)
        {
            return null;
        }

        var runner = typeof(Source).Assembly;
        foreach (var frame in stack.GetFrames())
        {
            if (frame.GetFileName() is not { Length: > 0 } file || frame.GetMethod()?.DeclaringType?.Assembly == runner)
            {
                continue;
            }

            if (ProjectRelativePath(projectRoot, file) is { } relative)
            {
                return new SourceLocation(
                    relative,
                    Math.Max(1, frame.GetFileLineNumber()),
                    Math.Max(1, frame.GetFileColumnNumber())
                );
            }
        }

        return null;
    }
}
