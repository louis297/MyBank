using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>CH1 R9: the error kinds and their statuses, written once at the top, as the field kind of Error lists them.</summary>
public static class ErrorKindCheck
{
    private const string Place = "x-error-kinds";

    public static IEnumerable<ContractFailure> Run(VersionFolder version) => version.Description is { } description ? Run(description) : [];

    public static IEnumerable<ContractFailure> Run(Description description) =>
        description.Json is { } json
            ? Check(json).Select(what => new ContractFailure(description.Path, Place, what))
            : [];

    private static IEnumerable<string> Check(JsonObject json)
    {
        if (json[Place] is not JsonObject kinds)
        {
            yield return "no x-error-kinds at the top of the description";
            yield break;
        }

        foreach (var (kind, statuses) in kinds)
        {
            if (statuses is not JsonArray { Count: > 0 } list)
            {
                yield return $"the kind {kind} has no status";
                continue;
            }

            foreach (var status in list)
            {
                if (JsonText.Integer(status) is not { } number || number is < 400 or > 599)
                {
                    yield return $"the kind {kind} has the status {JsonText.Of(status)}, which is not from 400 to 599";
                }
            }
        }

        if (ErrorKinds.Listed(json) is not { } listed)
        {
            yield return "the field kind of the schema Error has no x-extensible-enum";
            yield break;
        }

        var written = kinds.Select(pair => pair.Key).ToList();
        foreach (var kind in written.Except(listed))
        {
            yield return $"the kind {kind} is not a value of the x-extensible-enum of the field kind of Error";
        }

        foreach (var kind in listed.Except(written))
        {
            yield return $"the value {kind} of the field kind of Error is not a kind of x-error-kinds";
        }

        if (written.Order().SequenceEqual(listed.Order()) && !written.SequenceEqual(listed))
        {
            yield return "the kinds are in another order than the values of the field kind of Error";
        }
    }
}
