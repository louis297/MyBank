using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// The made-up routes that a test adds to its copy of the description (CH1, Test list, R5 and R6), written as R6
/// says, with their schemas and their examples: GET and POST /v1/accounts/{accountNumber}/things.
/// </summary>
public static class MadeUp
{
    public const string Path = "/v1/accounts/{accountNumber}/things";
    public const string GetPlace = "GET " + Path;
    public const string PostPlace = "POST " + Path;

    /// <summary>What goes under <c>paths</c> of the description.</summary>
    public const string Paths = """
          /v1/accounts/{accountNumber}/things:
            get:
              operationId: getThings
              description: The things of an account.
              parameters:
                - name: accountNumber
                  in: path
                  required: true
                  description: The account whose things these are.
                  schema:
                    $ref: '#/components/schemas/AccountNumber'
                - name: fromDate
                  in: query
                  description: The first business date of the things.
                  schema:
                    $ref: '#/components/schemas/BusinessDate'
              responses:
                '200':
                  description: The things.
                  headers:
                    MyBank-Contract-Version:
                      $ref: '#/components/headers/ContractVersion'
                    Cache-Control:
                      $ref: '#/components/headers/CacheControl'
                  content:
                    application/json:
                      schema:
                        $ref: '#/components/schemas/Things'
                default:
                  $ref: '#/components/responses/Error'
            post:
              operationId: addThing
              description: Adds a thing to an account.
              parameters:
                - name: accountNumber
                  in: path
                  required: true
                  description: The account to add the thing to.
                  schema:
                    $ref: '#/components/schemas/AccountNumber'
              requestBody:
                required: true
                content:
                  application/json:
                    schema:
                      $ref: '#/components/schemas/ThingInstruction'
              responses:
                '200':
                  description: The bank's answer.
                  headers:
                    MyBank-Contract-Version:
                      $ref: '#/components/headers/ContractVersion'
                    Cache-Control:
                      $ref: '#/components/headers/CacheControl'
                  content:
                    application/json:
                      schema:
                        $ref: '#/components/schemas/ThingAnswer'
                default:
                  $ref: '#/components/responses/Error'
        """;

    public const string Schemas = """
            Things:
              description: The things of an account.
              type: object
              required: [accountNumber, things]
              properties:
                accountNumber:
                  description: The account.
                  x-origin: bank
                  $ref: '#/components/schemas/AccountNumber'
                things:
                  description: The things, oldest first.
                  x-origin: bank
                  type: array
                  maxItems: 100
                  items:
                    $ref: '#/components/schemas/Thing'
            Thing:
              description: One thing.
              type: object
              required: [thingId, valueDate, amount]
              properties:
                thingId:
                  description: The id of the thing.
                  x-origin: bank
                  $ref: '#/components/schemas/Id'
                valueDate:
                  description: The business date the thing counts from.
                  x-origin: iso20022
                  x-iso20022:
                    - element: Value Date
                      message: camt.053.001.08
                  $ref: '#/components/schemas/BusinessDate'
                bookedDateTime:
                  description: When the bank recorded the thing.
                  x-origin: bank
                  $ref: '#/components/schemas/Instant'
                amount:
                  description: How much.
                  x-origin: iso20022
                  x-iso20022:
                    - element: Amount
                      message: camt.053.001.08
                  $ref: '#/components/schemas/Money'
                kind:
                  description: The kind of thing. A closed enumeration.
                  x-origin: bank
                  type: string
                  enum: [small, large]
                name:
                  description: A name for the thing.
                  x-origin: bank
                  $ref: '#/components/schemas/Text'
                  maxLength: 70
            ThingInstruction:
              description: What a client asks for.
              type: object
              additionalProperties: false
              required: [instructionId, amount]
              properties:
                instructionId:
                  description: The client's id for the instruction.
                  x-origin: iso20022
                  x-iso20022:
                    - element: Instruction Identification
                      message: pain.001.001.09
                  $ref: '#/components/schemas/Id'
                amount:
                  description: How much.
                  x-origin: iso20022
                  x-iso20022:
                    - element: Instructed Amount
                      message: pain.001.001.09
                  $ref: '#/components/schemas/Money'
                note:
                  description: A note on the thing.
                  x-origin: bank
                  $ref: '#/components/schemas/ThingNote'
            ThingNote:
              description: A note on a thing.
              type: object
              additionalProperties: false
              required: [text]
              properties:
                text:
                  description: The text of the note.
                  x-origin: bank
                  $ref: '#/components/schemas/Text'
                  maxLength: 140
            ThingAnswer:
              description: The bank's answer to an instruction.
              type: object
              required: [thingId, status]
              properties:
                thingId:
                  description: The id of the thing.
                  x-origin: bank
                  $ref: '#/components/schemas/Id'
                status:
                  description: What became of the instruction. An open enumeration; a client treats a value it does not know as pending.
                  x-origin: bank
                  type: string
                  maxLength: 35
                  x-extensible-enum: [accepted, rejected]

        """;

    public const string GetResponse = """
        {
          "accountNumber": "99-0001-0000045-000",
          "things": [
            {
              "thingId": "T-1",
              "valueDate": "2026-12-21",
              "bookedDateTime": "2026-12-21T01:02:03Z",
              "amount": { "amount": "10.50", "currency": "NZD" },
              "kind": "small",
              "name": "Te Whānau"
            }
          ]
        }
        """;

    public const string PostRequest = """
        {
          "instructionId": "I-1",
          "amount": { "amount": "10.50", "currency": "NZD" },
          "note": { "text": "For the things." }
        }
        """;

    public const string PostResponse = """
        { "thingId": "T-1", "status": "accepted" }
        """;

    public static string GetResponseExample => $"{ContractCopy.Examples}/getThings/oneThing.response.json";

    public static string PostRequestExample => $"{ContractCopy.Examples}/addThing/smallThing.request.json";

    public static string PostResponseExample => $"{ContractCopy.Examples}/addThing/smallThing.response.json";

    public static JsonObject Get(JsonObject description) => description["paths"]![Path]!["get"]!.AsObject();

    public static JsonObject Post(JsonObject description) => description["paths"]![Path]!["post"]!.AsObject();

    public static JsonObject Schema(JsonObject description, string name) => description["components"]!["schemas"]![name]!.AsObject();

    public static JsonObject Field(JsonObject description, string schema, string field) =>
        Schema(description, schema)["properties"]![field]!.AsObject();

    /// <summary>Adds the routes, their schemas and their examples to a copy, beside whatever its description holds.</summary>
    public static void AddTo(ContractCopy copy)
    {
        var hasPaths = Description.Read(copy.Root, ContractCopy.Description).Json!["paths"] is JsonObject { Count: > 0 };
        copy.Replace(ContractCopy.Description, hasPaths ? "\npaths:\n" : "\npaths: {}\n", "\npaths:\n" + Paths + "\n");
        copy.Replace(ContractCopy.Description, "\n  schemas:\n", "\n  schemas:\n" + Schemas);
        copy.Write(GetResponseExample, GetResponse);
        copy.Write(PostRequestExample, PostRequest);
        copy.Write(PostResponseExample, PostResponse);
    }
}
