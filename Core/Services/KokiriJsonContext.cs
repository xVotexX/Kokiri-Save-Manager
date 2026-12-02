using System.Text.Json.Serialization;
using Kokiri_Save_Manager.Core.Models;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>Source-generated JSON serialization (trimming/AOT friendly).</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(BackupManifest))]
internal partial class KokiriJsonContext : JsonSerializerContext;
