using System.Text;
using System.Text.Json;
using PiDF.Cloud;

namespace PiDF.Tests;

public sealed class CloudJobPolicyTests
{
    private static PrintJob Job(
        PrintJobStatus status = PrintJobStatus.Pending,
        int attempts = 0,
        DateTimeOffset? claimedAt = null,
        DateTimeOffset? nextAttemptAt = null)
    {
        var now = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        return new PrintJob
        {
            Id = Guid.NewGuid(),
            AccountId = Guid.NewGuid(),
            FileName = "etiqueta.pdf",
            StoragePath = "cuenta/trabajo/etiqueta.pdf",
            Status = status,
            Attempts = attempts,
            ClaimedAt = claimedAt,
            NextAttemptAt = nextAttemptAt,
            CreatedAt = now,
            ExpiresAt = JobPolicy.ExpiryFor(now, 30),
        };
    }

    [Fact]
    public void BackoffGrowsAndNeverExceedsTheCap()
    {
        Assert.Equal(TimeSpan.Zero, JobPolicy.BackoffFor(0));
        Assert.Equal(TimeSpan.FromSeconds(10), JobPolicy.BackoffFor(1));
        Assert.True(JobPolicy.BackoffFor(3) > JobPolicy.BackoffFor(2));
        Assert.True(JobPolicy.BackoffFor(4) > JobPolicy.BackoffFor(3));

        // Da igual cuántos fallos acumule: la espera no crece sin límite y el trabajo
        // sigue pendiente en lugar de darse por perdido.
        Assert.Equal(JobPolicy.MaximumBackoff, JobPolicy.BackoffFor(40));
        Assert.True(JobPolicy.BackoffFor(500) <= JobPolicy.MaximumBackoff);
    }

    [Fact]
    public void LeaseExpiresOnlyForJobsInProgress()
    {
        var now = DateTimeOffset.UtcNow;
        var lease = TimeSpan.FromMinutes(5);

        Assert.True(JobPolicy.IsLeaseExpired(Job(PrintJobStatus.Printing, claimedAt: now.AddMinutes(-6)), now, lease));
        Assert.False(JobPolicy.IsLeaseExpired(Job(PrintJobStatus.Printing, claimedAt: now.AddMinutes(-1)), now, lease));
        Assert.False(JobPolicy.IsLeaseExpired(Job(PrintJobStatus.Pending, claimedAt: now.AddHours(-1)), now, lease));
        Assert.False(JobPolicy.IsLeaseExpired(Job(PrintJobStatus.Printed, claimedAt: now.AddHours(-1)), now, lease));
    }

    [Fact]
    public void ReadyRespectsTheRetryWait()
    {
        var now = DateTimeOffset.UtcNow;

        Assert.True(JobPolicy.IsReady(Job(), now));
        Assert.False(JobPolicy.IsReady(Job(nextAttemptAt: now.AddMinutes(2)), now));
        Assert.True(JobPolicy.IsReady(Job(nextAttemptAt: now.AddSeconds(-1)), now));
        Assert.False(JobPolicy.IsReady(Job(PrintJobStatus.Printed), now));
    }

    [Fact]
    public void RetentionIsThirtyDaysByDefault()
    {
        var created = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var expiry = JobPolicy.ExpiryFor(created, 30);

        Assert.Equal(created.AddDays(30), expiry);
        Assert.False(JobPolicy.IsExpired(Job() with { ExpiresAt = expiry }, created.AddDays(29)));
        Assert.True(JobPolicy.IsExpired(Job() with { ExpiresAt = expiry }, created.AddDays(31)));
    }

    [Fact]
    public void HashingDetectsACorruptedFile()
    {
        var content = Encoding.UTF8.GetBytes("documento de prueba");
        var hash = FileHashing.ComputeSha256(content);

        Assert.Equal(64, hash.Length);
        Assert.True(FileHashing.Matches(content, hash));
        Assert.True(FileHashing.Matches(content, hash.ToUpperInvariant()));
        Assert.False(FileHashing.Matches(Encoding.UTF8.GetBytes("documento de pruebo"), hash));

        // Sin huella no se rechaza nada: la comprobación es opcional.
        Assert.True(FileHashing.Matches(content, null));
    }

    [Fact]
    public void DescribingAJobShowsStatusAndAttempts()
    {
        Assert.Equal("Pendiente", JobPolicy.Describe(Job()));
        Assert.Equal("Pendiente · 3 intento(s)", JobPolicy.Describe(Job(attempts: 3)));
        Assert.Equal("Impreso", JobPolicy.Describe(Job(PrintJobStatus.Printed)));
    }

    [Theory]
    [InlineData(PrintJobStatus.Pending, "pending")]
    [InlineData(PrintJobStatus.Claimed, "claimed")]
    [InlineData(PrintJobStatus.Printing, "printing")]
    [InlineData(PrintJobStatus.Printed, "printed")]
    [InlineData(PrintJobStatus.Cancelled, "cancelled")]
    public void TheStatusTravelsAsTheDatabaseEnumText(PrintJobStatus status, string stored)
        => Assert.Equal(stored, PrintJob.ToSql(status));

    [Theory]
    [InlineData("pending", PrintJobStatus.Pending)]
    [InlineData("claimed", PrintJobStatus.Claimed)]
    [InlineData("printing", PrintJobStatus.Printing)]
    [InlineData("printed", PrintJobStatus.Printed)]
    [InlineData("cancelled", PrintJobStatus.Cancelled)]
    [InlineData("desconocido", PrintJobStatus.Pending)]
    public void ReadingAJobUnderstandsTheDatabaseEnumText(string stored, PrintJobStatus expected)
    {
        // La columna status es un enum de PostgreSQL: PostgREST la devuelve como texto.
        var json = """{"file_name":"etiqueta.pdf","storage_path":"cuenta/trabajo/etiqueta.pdf","status":"@@"}"""
            .Replace("@@", stored, StringComparison.Ordinal);

        using var row = JsonDocument.Parse(json);

        Assert.Equal(expected, PrintJob.FromJson(row.RootElement).Status);
    }
}

public sealed class PrintQueueAgentTests
{
    private sealed class FakeTransport : IPrintQueueTransport
    {
        public PrintJob? NextJob { get; set; }

        public byte[] Content { get; set; } = [];

        public List<string> Calls { get; } = [];

        public string? FailureReason { get; private set; }

        public TimeSpan? FailureRetryIn { get; private set; }

        public bool DeletedFileAfterPrint { get; private set; }

        public int Heartbeats { get; private set; }

        public Task<PrintJob?> ClaimNextAsync(CancellationToken cancellationToken)
        {
            Calls.Add("claim");
            var job = NextJob;
            NextJob = null;
            return Task.FromResult(job);
        }

        public Task<byte[]> DownloadAsync(PrintJob job, CancellationToken cancellationToken)
            => Task.FromResult(Content);

        public Task MarkPrintingAsync(PrintJob job, CancellationToken cancellationToken)
        {
            Calls.Add("printing");
            return Task.CompletedTask;
        }

        public Task MarkPrintedAsync(PrintJob job, bool deleteFile, CancellationToken cancellationToken)
        {
            Calls.Add("printed");
            DeletedFileAfterPrint = deleteFile;
            return Task.CompletedTask;
        }

        public Task ReportFailureAsync(PrintJob job, string reason, TimeSpan retryIn, CancellationToken cancellationToken)
        {
            Calls.Add("failure");
            FailureReason = reason;
            FailureRetryIn = retryIn;
            return Task.CompletedTask;
        }

        public Task HeartbeatAsync(CancellationToken cancellationToken)
        {
            Heartbeats++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePrinter : IJobPrinter
    {
        public Exception? Throw { get; set; }

        public int Printed { get; private set; }

        public byte[]? LastContent { get; private set; }

        public Task PrintAsync(PrintJob job, byte[] content, CancellationToken cancellationToken)
        {
            if (Throw is not null)
            {
                throw Throw;
            }

            Printed++;
            LastContent = content;
            return Task.CompletedTask;
        }
    }

    private static PrintJob Job(byte[] content, int attempts = 0) => new()
    {
        Id = Guid.NewGuid(),
        AccountId = Guid.NewGuid(),
        FileName = "etiqueta.pdf",
        StoragePath = "cuenta/trabajo/etiqueta.pdf",
        Sha256 = FileHashing.ComputeSha256(content),
        Attempts = attempts,
        Status = PrintJobStatus.Claimed,
        CreatedAt = DateTimeOffset.UtcNow,
        ClaimedAt = DateTimeOffset.UtcNow,
        ExpiresAt = DateTimeOffset.UtcNow.AddDays(30),
    };

    [Fact]
    public async Task PrintsAndMarksTheJobAsDone()
    {
        var content = Encoding.UTF8.GetBytes("%PDF-1.7 etiqueta");
        var transport = new FakeTransport { NextJob = Job(content), Content = content };
        var printer = new FakePrinter();
        var agent = new PrintQueueAgent(transport, printer, TimeSpan.Zero);

        var result = await agent.ProcessNextAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PrintOutcome.Printed, result.Outcome);
        Assert.Equal(1, printer.Printed);
        Assert.Equal(content, printer.LastContent);
        Assert.Equal(["claim", "printing", "printed"], transport.Calls);
    }

    [Fact]
    public async Task WhenThereIsNothingToDoItReturnsIdle()
    {
        var agent = new PrintQueueAgent(new FakeTransport(), new FakePrinter(), TimeSpan.Zero);

        var result = await agent.ProcessNextAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PrintOutcome.Idle, result.Outcome);
        Assert.Null(result.Job);
    }

    [Fact]
    public async Task APrinterFailureLeavesTheJobPendingInsteadOfFailingIt()
    {
        var content = Encoding.UTF8.GetBytes("%PDF-1.7 etiqueta");
        var transport = new FakeTransport { NextJob = Job(content, attempts: 2), Content = content };
        var printer = new FakePrinter { Throw = new InvalidOperationException("La impresora no responde.") };
        var agent = new PrintQueueAgent(transport, printer, TimeSpan.Zero);

        var result = await agent.ProcessNextAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PrintOutcome.Retried, result.Outcome);
        Assert.Equal(0, printer.Printed);

        // El trabajo no se marca como fallido: se anota el motivo y la espera.
        Assert.Equal("La impresora no responde.", transport.FailureReason);
        Assert.Equal(JobPolicy.BackoffFor(3), transport.FailureRetryIn);
        Assert.DoesNotContain("printed", transport.Calls);
        Assert.Equal(3, result.Job?.Attempts);
    }

    [Fact]
    public async Task ACorruptedFileIsNeverPrinted()
    {
        var content = Encoding.UTF8.GetBytes("%PDF-1.7 etiqueta");
        var transport = new FakeTransport { NextJob = Job(content), Content = content };
        transport.NextJob = transport.NextJob! with { Sha256 = FileHashing.ComputeSha256(Encoding.UTF8.GetBytes("otra cosa")) };
        var printer = new FakePrinter();
        var agent = new PrintQueueAgent(transport, printer, TimeSpan.Zero);

        var result = await agent.ProcessNextAsync(TestContext.Current.CancellationToken);

        Assert.Equal(PrintOutcome.Retried, result.Outcome);
        Assert.Equal(0, printer.Printed);
        Assert.Contains("dañado", transport.FailureReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeletingAfterPrintingIsOptional()
    {
        var content = Encoding.UTF8.GetBytes("%PDF-1.7 etiqueta");
        var transport = new FakeTransport { NextJob = Job(content), Content = content };
        var agent = new PrintQueueAgent(transport, new FakePrinter(), TimeSpan.Zero)
        {
            DeleteAfterPrinting = true,
        };

        await agent.ProcessNextAsync(TestContext.Current.CancellationToken);

        Assert.True(transport.DeletedFileAfterPrint);
    }
}
