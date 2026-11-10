using System.Globalization;
using System.Net;
using System.Text.Json;
using Moq;
using Mjcheetham.OctopusEnergy.Cli;

namespace Mjcheetham.OctopusEnergy.Tests;

[Collection(nameof(CliConsoleCollection))]
public sealed class AccountAgreementsCommandTests
{
    private const string AccountNumber = "A-12345678";
    private static readonly DateTimeOffset Snapshot = new(2026, 10, 25, 1, 30, 0, TimeSpan.FromHours(1));

    [Theory]
    [InlineData("E-1R-AGILE-24-10-01-A", "AGILE-24-10-01", "json")]
    [InlineData("E-1R-AGILE-24-10-01-A", "AGILE-24-10-01", "tsv")]
    [InlineData("CUSTOM", null, "json")]
    [InlineData("CUSTOM", null, "tsv")]
    public async Task ExposesDerivedProductCodesWithoutGuessing(string tariffCode, string? productCode, string format)
    {
        var account = new Account
        {
            Number = AccountNumber,
            Properties =
            [
                new AccountProperty
                {
                    Id = 101,
                    GasMeterPoints = [],
                    ElectricityMeterPoints =
                    [
                        new ElectricityMeterPoint
                        {
                            Mpan = "0012345678901",
                            Meters = [],
                            Agreements = [Agreement(tariffCode, DateTimeOffset.UnixEpoch)]
                        }
                    ]
                }
            ]
        };
        var connection = CreateConnection(account);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);
        string[] fieldArgs = format == "tsv" ? ["--fields", "product_code,tariff_code"] : [];

        int code = await app.RunAsync(["account", "agreements", AccountNumber, "-o", format, .. fieldArgs]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "tsv")
        {
            Assert.Equal($"{productCode}\t{tariffCode}{Environment.NewLine}", stdio.Output.ToString());
        }
        else
        {
            using var json = JsonDocument.Parse(stdio.Output.ToString());
            Assert.Equal(1, json.RootElement.GetArrayLength());
            Assert.Equal(productCode, json.RootElement[0].GetProperty("product_code").GetString());
        }
    }

    [Fact]
    public async Task SnapshotUsesHalfOpenWindowsAndPropertyOccupancy()
    {
        var connection = CreateConnection(CreateAccount());
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(
            ["account", "agreements", AccountNumber, "--at", Snapshot.ToString("O", CultureInfo.InvariantCulture)]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(["CURRENT", "EXPORT", "GAS"], TariffCodes(json));
        var current = json.RootElement[0];
        Assert.Equal(AccountNumber, current.GetProperty("account_number").GetString());
        Assert.Equal(101, current.GetProperty("property_id").GetInt64());
        Assert.Equal("1 Example Street", current.GetProperty("address").GetString());
        Assert.Equal("0012345678901", current.GetProperty("meter_point").GetString());
        Assert.Equal("import", current.GetProperty("direction").GetString());
        Assert.Equal(Snapshot.AddDays(30), current.GetProperty("valid_to").GetDateTimeOffset());
        Assert.Equal("export", json.RootElement[1].GetProperty("direction").GetString());
        Assert.Equal(JsonValueKind.Null, json.RootElement[2].GetProperty("direction").ValueKind);
        connection.Verify(value => value.Get<Account>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(1, "CURRENT")]
    [InlineData(30, "FUTURE")]
    public async Task SnapshotIncludesNewlyOccupiedPropertiesAndSwitchesTariffs(int days, string expectedTariff)
    {
        var connection = CreateConnection(CreateAccount());
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(
            ["account", "agreements", AccountNumber, "--at", Snapshot.AddDays(days).ToString("O", CultureInfo.InvariantCulture)]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal([expectedTariff, "EXPORT", "GAS", "FUTURE-PROPERTY"], TariffCodes(json));
    }

    [Fact]
    public async Task HistoricalSnapshotIncludesThenActivePropertiesAndTariffs()
    {
        var connection = CreateConnection(CreateAccount());
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(
            ["account", "agreements", AccountNumber, "--at", Snapshot.AddDays(-1).ToString("O", CultureInfo.InvariantCulture)]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(["OLD", "EXPORT", "GAS", "FORMER"], TariffCodes(json));
    }

    [Fact]
    public async Task DefaultsToCurrentAgreementsRatherThanAllOpenEndedAgreements()
    {
        var account = new Account
        {
            Number = AccountNumber,
            Properties =
            [
                new AccountProperty
                {
                    Id = 101,
                    GasMeterPoints = [],
                    ElectricityMeterPoints =
                    [
                        new ElectricityMeterPoint
                        {
                            Mpan = "0012345678901",
                            Meters = [],
                            Agreements =
                            [
                                Agreement("ACTIVE", DateTimeOffset.UnixEpoch),
                                Agreement("EXPIRED", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddDays(1)),
                                Agreement("SCHEDULED", DateTimeOffset.MaxValue)
                            ]
                        }
                    ]
                }
            ]
        };
        var connection = CreateConnection(account);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["account", "agreements", AccountNumber]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(["ACTIVE"], TariffCodes(json));
    }

    [Fact]
    public async Task AllIncludesHistoryAndSchedulesWithoutDuplicatingMeterSerials()
    {
        var connection = CreateConnection(CreateAccount());
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["account", "agreements", AccountNumber, "--all"]);
        using var json = JsonDocument.Parse(stdio.Output.ToString());

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Equal(["OLD", "CURRENT", "FUTURE", "EXPORT", "GAS", "FORMER", "FUTURE-PROPERTY"], TariffCodes(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task SelectedFieldsPreserveContextAndValidity(string? format)
    {
        var connection = CreateConnection(CreateAccount());
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);
        string[] outputArgs = format is null ? [] : ["-o", format];
        string at = Snapshot.ToString("O", CultureInfo.InvariantCulture);

        int code = await app.RunAsync(
            ["account", "agreements", AccountNumber, "--at", at,
                "--fields", "tariff_code,meter_point,valid_to,address,property_id", .. outputArgs]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        string to = Snapshot.AddDays(30).ToString("O", CultureInfo.InvariantCulture);
        if (format == "tsv")
        {
            Assert.Equal(string.Join(Environment.NewLine,
                $"CURRENT\t0012345678901\t{to}\t1 Example Street\t101",
                "EXPORT\t0012345678902\t\t1 Example Street\t101",
                "GAS\t0012345678\t\t1 Example Street\t101") + Environment.NewLine,
                stdio.Output.ToString());
        }
        else
        {
            string[][] expected =
            [
                ["TARIFF", "METER POINT", "TO", "ADDRESS", "PROPERTY"],
                ["CURRENT", "0012345678901", to, "1 Example Street", "101"],
                ["EXPORT", "0012345678902", "-", "1 Example Street", "101"],
                ["GAS", "0012345678", "-", "1 Example Street", "101"]
            ];
            Assert.Equal(expected, stdio.GetTableRows());
        }
    }

    [Theory]
    [InlineData("json")]
    [InlineData("table")]
    [InlineData("tsv")]
    public async Task EmptyResultsRespectTheOutputFormat(string format)
    {
        var connection = CreateConnection(new Account { Number = AccountNumber, Properties = [] });
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["account", "agreements", AccountNumber, "-o", format]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        if (format == "json")
        {
            using var json = JsonDocument.Parse(stdio.Output.ToString());
            Assert.Equal(0, json.RootElement.GetArrayLength());
        }
        else if (format == "tsv")
        {
            Assert.Empty(stdio.Output.ToString());
        }
        else
        {
            Assert.Equal(["FUEL", "DIRECTION", "METER POINT", "TARIFF"], Assert.Single(stdio.GetTableRows()));
        }
    }

    [Theory]
    [InlineData("account agreements")]
    [InlineData("account agreements A-12345678 --at invalid")]
    [InlineData("account agreements A-12345678 --all --at 2026-10-25")]
    [InlineData("account agreements A-12345678 --fields unknown")]
    [InlineData("account agreements A-12345678 --output json --fields tariff_code")]
    public async Task InvalidInputFailsBeforeRequesting(string arguments)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(2, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.NotEmpty(stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HelpDoesNotRequireCredentials()
    {
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(stdio);

        int code = await app.RunAsync(["account", "agreements", "--help"]);

        Assert.Equal(0, code);
        Assert.Empty(stdio.Error.ToString());
        Assert.Contains("--at", stdio.Output.ToString());
        Assert.Contains("--all", stdio.Output.ToString());
        Assert.Contains("valid_to", stdio.Output.ToString());
    }

    [Fact]
    public async Task PreservesApiErrorsOnStderr()
    {
        const string response = """{"detail":"Account not found."}""";
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Get<Account>(It.IsAny<Uri>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ApiException(HttpStatusCode.NotFound,
                new Uri($"https://api.octopus.energy/v1/accounts/{AccountNumber}/"), response));
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["account", "agreements", AccountNumber]);

        Assert.Equal(1, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains(response, stdio.Error.ToString());
    }

    [Fact]
    public async Task CancellationPreservesTheExitCode()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        using var stdio = new ConsoleCapture();
        using var app = new CliApplication(connection.Object, stdio);

        int code = await app.RunAsync(["account", "agreements", AccountNumber], cts.Token);

        Assert.Equal(130, code);
        Assert.Empty(stdio.Output.ToString());
        Assert.Contains("cancelled", stdio.Error.ToString());
        connection.VerifyNoOtherCalls();
    }

    private static string[] TariffCodes(JsonDocument json) =>
        json.RootElement.EnumerateArray().Select(value => value.GetProperty("tariff_code").GetString()!).ToArray();

    private static Mock<IConnection> CreateConnection(Account account)
    {
        var connection = new Mock<IConnection>(MockBehavior.Strict);
        connection.Setup(value => value.Get<Account>(
                new Uri($"accounts/{AccountNumber}/", UriKind.Relative), It.IsAny<CancellationToken>()))
            .ReturnsAsync(account);
        return connection;
    }

    private static TariffAgreement Agreement(string code, DateTimeOffset from, DateTimeOffset? to = null) =>
        new() { TariffCode = code, ValidFrom = from, ValidTo = to };

    private static Account CreateAccount() => new()
    {
        Number = AccountNumber,
        Properties =
        [
            new AccountProperty
            {
                Id = 101,
                AddressLine1 = "1 Example Street",
                MovedInAt = Snapshot.AddYears(-2),
                ElectricityMeterPoints =
                [
                    new ElectricityMeterPoint
                    {
                        Mpan = "0012345678901",
                        Meters = [new Meter { SerialNumber = "OLD-METER" }, new Meter { SerialNumber = "NEW-METER" }],
                        Agreements =
                        [
                            Agreement("OLD", Snapshot.AddYears(-1), Snapshot),
                            Agreement("CURRENT", Snapshot, Snapshot.AddDays(30)),
                            Agreement("FUTURE", Snapshot.AddDays(30))
                        ]
                    },
                    new ElectricityMeterPoint
                    {
                        Mpan = "0012345678902",
                        IsExport = true,
                        Meters = [],
                        Agreements = [Agreement("EXPORT", Snapshot.AddYears(-1))]
                    }
                ],
                GasMeterPoints =
                [
                    new GasMeterPoint
                    {
                        Mprn = "0012345678",
                        Meters = [],
                        Agreements = [Agreement("GAS", Snapshot.AddYears(-1))]
                    }
                ]
            },
            new AccountProperty
            {
                Id = 102,
                MovedInAt = Snapshot.AddYears(-2),
                MovedOutAt = Snapshot,
                ElectricityMeterPoints = [],
                GasMeterPoints =
                [
                    new GasMeterPoint
                    {
                        Mprn = "0012345679",
                        Meters = [],
                        Agreements = [Agreement("FORMER", Snapshot.AddYears(-1))]
                    }
                ]
            },
            new AccountProperty
            {
                Id = 103,
                MovedInAt = Snapshot.AddDays(1),
                GasMeterPoints = [],
                ElectricityMeterPoints =
                [
                    new ElectricityMeterPoint
                    {
                        Mpan = "0012345678903",
                        Meters = [],
                        Agreements = [Agreement("FUTURE-PROPERTY", Snapshot.AddYears(-1))]
                    }
                ]
            }
        ]
    };
}
