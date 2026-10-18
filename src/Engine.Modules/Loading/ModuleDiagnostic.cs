namespace OpenEngine.Modules.Loading;

/// <summary>
/// One reason a module or a set of modules could not be loaded. Codes are stable and are meant
/// to be shown to a human as-is.
/// </summary>
/// <param name="Code">Machine-readable code, for example <c>abi.mismatch</c>.</param>
/// <param name="ModuleId">Module that produced the diagnostic, when known.</param>
/// <param name="Message">Human-readable explanation.</param>
public sealed record ModuleDiagnostic(string Code, string? ModuleId, string Message);
