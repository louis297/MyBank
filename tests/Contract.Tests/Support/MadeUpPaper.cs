using System.Text.Json.Nodes;

namespace MyBank.Contract.Tests;

/// <summary>
/// The made-up route whose result is a document (CH8, Test list, R29 and R30), written as CH1 R6 says, with its
/// example: GET /v1/accounts/{accountNumber}/papers/{paperDate}.
/// </summary>
public static class MadeUpPaper
{
    public const string Path = "/v1/accounts/{accountNumber}/papers/{paperDate}";
    public const string Place = "GET " + Path;

    /// <summary>What goes under <c>paths</c> of the description.</summary>
    public const string Paths = """
          /v1/accounts/{accountNumber}/papers/{paperDate}:
            get:
              operationId: getPaper
              description: The paper of an account for one business date.
              parameters:
                - name: accountNumber
                  in: path
                  required: true
                  description: The account whose paper it is.
                  schema:
                    $ref: '#/components/schemas/AccountNumber'
                - name: paperDate
                  in: path
                  required: true
                  description: The business date of the paper.
                  schema:
                    $ref: '#/components/schemas/BusinessDate'
              responses:
                '200':
                  description: The paper.
                  headers:
                    MyBank-Contract-Version:
                      $ref: '#/components/headers/ContractVersion'
                    Cache-Control:
                      $ref: '#/components/headers/CacheControl'
                  content:
                    application/xml:
                      x-iso20022-message: camt.053.001.08
                      x-iso20022-elements:
                        - GrpHdr/MsgId
                        - GrpHdr/CreDtTm
                        - Stmt/Id
                        - Stmt/Acct/Id/Othr/Id
                        - Stmt/Bal/Tp/CdOrPrtry/Cd
                        - Stmt/Bal/Amt
                        - Stmt/Bal/CdtDbtInd
                        - Stmt/Bal/Dt/Dt
                default:
                  $ref: '#/components/responses/Error'
        """;

    /// <summary>A paper that holds each element of the list.</summary>
    public const string Paper = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08">
          <BkToCstmrStmt>
            <GrpHdr>
              <MsgId>P-1</MsgId>
              <CreDtTm>2026-12-21T01:02:03Z</CreDtTm>
            </GrpHdr>
            <Stmt>
              <Id>P-1</Id>
              <Acct><Id><Othr><Id>99-0001-0000045-000</Id></Othr></Id></Acct>
              <Bal>
                <Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp>
                <Amt Ccy="NZD">10.50</Amt>
                <CdtDbtInd>CRDT</CdtDbtInd>
                <Dt><Dt>2026-12-20</Dt></Dt>
              </Bal>
            </Stmt>
          </BkToCstmrStmt>
        </Document>

        """;

    public static string Folder => $"{ContractCopy.Examples}/getPaper";

    public static string Example => $"{Folder}/onePaper.response.xml";

    public static JsonObject Get(JsonObject description) => description["paths"]![Path]!["get"]!.AsObject();

    /// <summary>What the 200 of the route holds: its media types.</summary>
    public static JsonObject Content(JsonObject description) => Get(description)["responses"]!["200"]!["content"]!.AsObject();

    /// <summary>The media type of the paper.</summary>
    public static JsonObject Media(JsonObject description) => Content(description)["application/xml"]!.AsObject();

    /// <summary>Adds the route and its example to a copy, beside whatever its description holds.</summary>
    public static void AddTo(ContractCopy copy)
    {
        copy.Replace(ContractCopy.Description, "\npaths:\n", "\npaths:\n" + Paths + "\n");
        copy.Write(Example, Paper);
    }
}
