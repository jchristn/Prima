namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>The kind of a publishable artifact.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ArtifactKind
    {
        /// <summary>A .NET global tool, shipped framework-dependent via NuGet (<c>dotnet tool install</c>).</summary>
        DotnetTool,

        /// <summary>A GUI application (self-contained, wrapped in a desktop installer).</summary>
        Gui,

        /// <summary>A self-contained console application.</summary>
        Console
    }
}
