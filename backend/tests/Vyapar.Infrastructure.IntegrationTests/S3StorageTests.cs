using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Vyapar.Application.Storage;
using Vyapar.Infrastructure.Configuration;
using Vyapar.Infrastructure.Storage;
using static Vyapar.Infrastructure.IntegrationTests.ApiJson;

namespace Vyapar.Infrastructure.IntegrationTests;

/// <summary>
/// Runs only when an S3-compatible server is available, e.g.
/// <c>docker run -p 59000:9000 -e MINIO_ROOT_USER=vyapartest -e MINIO_ROOT_PASSWORD=vyapar-test-secret-1 minio/minio server /data</c>
/// with <c>VYAPAR_TEST_S3_ENDPOINT=http://localhost:59000</c> (and optionally <c>VYAPAR_TEST_S3_ACCESS_KEY</c>/<c>VYAPAR_TEST_S3_SECRET_KEY</c>).
/// </summary>
public sealed class S3FactAttribute : FactAttribute
{
    public S3FactAttribute()
    {
        if (string.IsNullOrEmpty(S3StorageTests.Endpoint)) Skip = "Set VYAPAR_TEST_S3_ENDPOINT to run S3 storage tests.";
    }
}

[Collection(ApiTestGroup.Name)]
public sealed class S3StorageTests(ApiTestFixture fixture)
{
    public static string? Endpoint => Environment.GetEnvironmentVariable("VYAPAR_TEST_S3_ENDPOINT");

    private static FileStorageOptions Options(string bucket) => new()
    {
        Provider = "S3",
        PublicBaseUrl = "/media",
        S3 = new S3StorageOptions
        {
            BucketName = bucket, ServiceUrl = Endpoint, ForcePathStyle = true, Region = "us-east-1", KeyPrefix = "test/",
            AccessKey = Environment.GetEnvironmentVariable("VYAPAR_TEST_S3_ACCESS_KEY") ?? "vyapartest",
            SecretKey = Environment.GetEnvironmentVariable("VYAPAR_TEST_S3_SECRET_KEY") ?? "vyapar-test-secret-1",
        },
    };

    private static async Task<string> BucketAsync()
    {
        var bucket = "vyapar-test-" + Guid.NewGuid().ToString("N")[..12];
        var settings = Options(bucket).S3;
        using var admin = new AmazonS3Client(new BasicAWSCredentials(settings.AccessKey, settings.SecretKey),
            new AmazonS3Config { ServiceURL = Endpoint, ForcePathStyle = true, AuthenticationRegion = settings.Region });
        await admin.PutBucketAsync(new PutBucketRequest { BucketName = bucket });
        return bucket;
    }

    [S3Fact]
    public async Task FilesAreStoredReadAndDeletedInTheBucket()
    {
        var options = Microsoft.Extensions.Options.Options.Create(Options(await BucketAsync()));
        using var storage = new S3FileStorageService(options);
        await using (var content = new MemoryStream("hello invoice"u8.ToArray()))
            await storage.SaveAsync("private/invoices/a.pdf", content, "application/pdf", CancellationToken.None);
        await using (var read = await storage.OpenReadAsync("private/invoices/a.pdf", CancellationToken.None))
        {
            Assert.NotNull(read);
            using var reader = new StreamReader(read!);
            Assert.Equal("hello invoice", await reader.ReadToEndAsync());
        }

        Assert.Null(await storage.OpenReadAsync("private/invoices/missing.pdf", CancellationToken.None));
        Assert.Throws<ArgumentException>(() => storage.GetPublicUrl("private/invoices/a.pdf"));
        Assert.Equal("/media/shops/logo.png", storage.GetPublicUrl("shops/logo.png"));
        await Assert.ThrowsAsync<ArgumentException>(() => storage.OpenReadAsync("../etc/passwd", CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => storage.OpenReadAsync("Upper/Case.png", CancellationToken.None));

        await storage.DeleteAsync("private/invoices/a.pdf", CancellationToken.None);
        await storage.DeleteAsync("private/invoices/a.pdf", CancellationToken.None); // a missing file is not an error
        Assert.Null(await storage.OpenReadAsync("private/invoices/a.pdf", CancellationToken.None));
    }

    [S3Fact]
    public async Task TheApiServesPublicImagesFromTheBucketButNeverPrivateFiles()
    {
        var settings = Options(await BucketAsync());
        await using var s3Api = fixture.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Configure<FileStorageOptions>(o =>
            {
                o.Provider = settings.Provider;
                o.PublicBaseUrl = settings.PublicBaseUrl;
                o.S3 = settings.S3;
            });
            services.RemoveAll<IFileStorageService>();
            services.AddSingleton<IFileStorageService, S3FileStorageService>();
        }));
        var owner = await fixture.OnboardAsync("s3-logo");
        using var client = s3Api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", owner.Token);

        var shop = await ReadAsync(await client.PostAsync($"/api/v1/shops/{owner.ShopId}/logo", ApiTestFiles.File(ShopTestData.Png, "logo.png", "image/png")), HttpStatusCode.OK);
        var path = new Uri(new Uri("http://localhost"), shop["logoUrl"]!.GetValue<string>()).AbsolutePath;
        Assert.StartsWith("/media/", path, StringComparison.Ordinal);
        using var anonymous = s3Api.CreateClient();
        using (var served = await anonymous.GetAsync(path))
        {
            Assert.Equal(HttpStatusCode.OK, served.StatusCode);
            Assert.Equal("image/png", served.Content.Headers.ContentType!.MediaType);
            Assert.Equal(ShopTestData.Png, await served.Content.ReadAsByteArrayAsync());
            Assert.Equal("nosniff", served.Headers.GetValues("X-Content-Type-Options").Single());
        }

        // Private documents and non-image files are never served from /media.
        var storage = s3Api.Services.GetRequiredService<IFileStorageService>();
        await using (var pdf = new MemoryStream("secret"u8.ToArray()))
            await storage.SaveAsync("private/invoices/x.pdf", pdf, "application/pdf", CancellationToken.None);
        await using (var html = new MemoryStream("<script>alert(1)</script>"u8.ToArray()))
            await storage.SaveAsync("shops/page.html", html, "text/html", CancellationToken.None);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/media/private/invoices/x.pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/media/shops/page.html")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/media/shops/missing.png")).StatusCode);
    }
}
