using System.Text.Json;

namespace MyBank.Migration.Extract;

/// <summary>
/// One place in an answer of Fineract: the request that was answered, the path of the member in the answer, and what stands
/// there.
/// </summary>
internal readonly record struct Member(string Request, string Path, JsonElement Value);
