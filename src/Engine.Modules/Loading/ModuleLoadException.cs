namespace OpenEngine.Modules.Loading;

/// <summary>Thrown when a module directory or manifest is unusable before validation starts.</summary>
public sealed class ModuleLoadException : Exception
{
    /// <summary>Creates the exception.</summary>
    public ModuleLoadException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with an inner cause.</summary>
    public ModuleLoadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
