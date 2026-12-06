using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EquipmentMonitoring.Application.DTOs;
using EquipmentMonitoring.Domain;
using EquipmentMonitoring.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace EquipmentMonitoring.Tests;

public class EquipmentApiTests
{
    private const string Endpoint = "/api/v1/equipment";

    [Fact]
    public async Task Get_Equipment_When_None_Exist_Returns_Empty_Array()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.GetAsync(Endpoint, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var equipment = await response.Content.ReadFromJsonAsync<EquipmentResponseDto[]>(cancellationToken);
        Assert.NotNull(equipment);
        Assert.Empty(equipment);
    }

    [Fact]
    public async Task Get_Equipment_Returns_All_Response_Fields()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var firstRequest = CreateValidRequest("SN-GET-001");
        var secondRequest = CreateValidRequest("SN-GET-002");
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var firstCreateResponse = await api.Client.PostAsJsonAsync(
            Endpoint,
            firstRequest,
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, firstCreateResponse.StatusCode);

        var firstCreated = await firstCreateResponse.Content.ReadFromJsonAsync<EquipmentResponseDto>(cancellationToken);
        Assert.NotNull(firstCreated);

        using var secondCreateResponse = await api.Client.PostAsJsonAsync(
            Endpoint,
            secondRequest,
            cancellationToken);
        Assert.Equal(HttpStatusCode.Created, secondCreateResponse.StatusCode);

        var secondCreated = await secondCreateResponse.Content.ReadFromJsonAsync<EquipmentResponseDto>(cancellationToken);
        Assert.NotNull(secondCreated);

        using var response = await api.Client.GetAsync(Endpoint, cancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var equipment = await response.Content.ReadFromJsonAsync<EquipmentResponseDto[]>(cancellationToken);
        Assert.NotNull(equipment);
        Assert.Equal(2, equipment.Length);

        var resultsById = equipment.ToDictionary(item => item.Id);
        Assert.Contains(firstCreated.Id, resultsById.Keys);
        Assert.Contains(secondCreated.Id, resultsById.Keys);

        AssertEquipmentResponse(resultsById[firstCreated.Id], firstRequest, firstCreated);
        AssertEquipmentResponse(resultsById[secondCreated.Id], secondRequest, secondCreated);
    }

    [Fact]
    public async Task Get_Equipment_Does_Not_Change_Database_Data()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = CreateValidRequest("SN-GET-READ-ONLY");
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var createResponse = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<EquipmentResponseDto>(cancellationToken);
        Assert.NotNull(created);

        Equipment before;
        await using (var scope = api.Services.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<EquipmentDbContext>();
            before = await dbContext.Equipments
                .AsNoTracking()
                .SingleAsync(equipment => equipment.Id == created.Id, cancellationToken);
        }

        using var response = await api.Client.GetAsync(Endpoint, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        await using var verificationScope = api.Services.CreateAsyncScope();
        var verificationContext = verificationScope.ServiceProvider.GetRequiredService<EquipmentDbContext>();
        var after = await verificationContext.Equipments
            .AsNoTracking()
            .SingleAsync(equipment => equipment.Id == created.Id, cancellationToken);

        Assert.Equal(before.Id, after.Id);
        Assert.Equal(before.Name, after.Name);
        Assert.Equal(before.Type, after.Type);
        Assert.Equal(before.SerialNumber, after.SerialNumber);
        Assert.Equal(before.Location, after.Location);
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.CreatedAt, after.CreatedAt);
        Assert.Equal(1, await verificationContext.Equipments.CountAsync(cancellationToken));
    }

    [Fact]
    public async Task Post_Valid_Equipment_Returns_Created()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(
            Endpoint,
            CreateValidRequest(),
            cancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Post_Valid_Equipment_Returns_All_Response_Fields_And_Generated_Id()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = CreateValidRequest();
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<EquipmentResponseDto>(cancellationToken);
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.Equal(request.Name, result.Name);
        Assert.Equal(request.Type, result.Type);
        Assert.Equal(request.SerialNumber, result.SerialNumber);
        Assert.Equal(request.Location, result.Location);
        Assert.False(string.IsNullOrWhiteSpace(result.Status));
        Assert.NotEqual(default, result.CreatedAt);
    }

    [Fact]
    public async Task Post_Valid_Equipment_Persists_It_In_Sqlite()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = CreateValidRequest();
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var result = await response.Content.ReadFromJsonAsync<EquipmentResponseDto>(cancellationToken);
        Assert.NotNull(result);

        await using var scope = api.Services.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<EquipmentDbContext>();
        var storedEquipment = await dbContext.Equipments
            .AsNoTracking()
            .SingleOrDefaultAsync(equipment => equipment.Id == result.Id, cancellationToken);

        Assert.NotNull(storedEquipment);
        Assert.Equal(request.SerialNumber, storedEquipment.SerialNumber);
    }

    [Fact]
    public async Task Post_Empty_Name_Returns_BadRequest_With_Name_Error()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = CreateValidRequest();
        request.Name = string.Empty;
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);

        await AssertBadRequestHasFieldsAsync(response, cancellationToken, "Name");
    }

    [Fact]
    public async Task Post_Name_Shorter_Than_Three_Characters_Returns_BadRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = CreateValidRequest();
        request.Name = "AB";
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_Missing_SerialNumber_Returns_BadRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = new
        {
            Name = "Датчик",
            Type = "Датчик",
            Location = "Лабораторія"
        };
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);

        await AssertBadRequestHasFieldsAsync(response, cancellationToken, "SerialNumber");
    }

    [Fact]
    public async Task Post_Invalid_Type_Returns_BadRequest()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = CreateValidRequest();
        request.Type = "Невідомий тип";
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);

        await AssertBadRequestHasFieldsAsync(response, cancellationToken, "Type");
    }

    [Fact]
    public async Task Post_Request_With_Multiple_Errors_Returns_All_Field_Names()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var request = new
        {
            Name = string.Empty,
            Type = "Невідомий тип",
            SerialNumber = string.Empty,
            Location = " "
        };
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);

        using var response = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);

        await AssertBadRequestHasFieldsAsync(
            response,
            cancellationToken,
            "Name",
            "Type",
            "SerialNumber",
            "Location");
    }

    [Fact]
    public async Task Post_Duplicate_SerialNumber_Returns_Conflict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var api = await ApiTestHost.CreateAsync(cancellationToken);
        var request = CreateValidRequest("SN-DUPLICATE");

        using var firstResponse = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);
        Assert.Equal(HttpStatusCode.Created, firstResponse.StatusCode);

        using var secondResponse = await api.Client.PostAsJsonAsync(Endpoint, request, cancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, secondResponse.StatusCode);
    }

    private static CreateEquipmentDto CreateValidRequest(string serialNumber = "SN-HTTP-001") => new()
    {
        Name = "Датчик",
        Type = "Датчик",
        SerialNumber = serialNumber,
        Location = "Лабораторія"
    };

    private static void AssertEquipmentResponse(
        EquipmentResponseDto actual,
        CreateEquipmentDto request,
        EquipmentResponseDto created)
    {
        Assert.Equal(created.Id, actual.Id);
        Assert.Equal(request.Name, actual.Name);
        Assert.Equal(request.Type, actual.Type);
        Assert.Equal(request.SerialNumber, actual.SerialNumber);
        Assert.Equal(request.Location, actual.Location);
        Assert.Equal(created.Status, actual.Status);
        Assert.Equal(created.CreatedAt, actual.CreatedAt);
    }

    private static async Task AssertBadRequestHasFieldsAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken,
        params string[] fieldNames)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var errors = document.RootElement.GetProperty("errors");

        foreach (var fieldName in fieldNames)
        {
            Assert.True(errors.TryGetProperty(fieldName, out var messages));
            Assert.Equal(JsonValueKind.Array, messages.ValueKind);
            Assert.True(messages.GetArrayLength() > 0);
        }
    }

    private sealed class ApiTestHost : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly EquipmentApiFactory _factory;

        private ApiTestHost(SqliteConnection connection, EquipmentApiFactory factory, HttpClient client)
        {
            _connection = connection;
            _factory = factory;
            Client = client;
        }

        public HttpClient Client { get; }
        public IServiceProvider Services => _factory.Services;

        public static async Task<ApiTestHost> CreateAsync(CancellationToken cancellationToken)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync(cancellationToken);
            var factory = new EquipmentApiFactory(connection);
            HttpClient? client = null;

            try
            {
                client = factory.CreateClient();
                await using var scope = factory.Services.CreateAsyncScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<EquipmentDbContext>();
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);

                return new ApiTestHost(connection, factory, client);
            }
            catch
            {
                client?.Dispose();
                await factory.DisposeAsync();
                await connection.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await _factory.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }

    private sealed class EquipmentApiFactory : WebApplicationFactory<Program>
    {
        private readonly SqliteConnection _connection;

        public EquipmentApiFactory(SqliteConnection connection)
        {
            _connection = connection;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("DatabaseProvider", "Sqlite");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<EquipmentDbContext>>();
                services.RemoveAll<EquipmentDbContext>();
                services.AddDbContext<EquipmentDbContext>(options => options.UseSqlite(_connection));
            });
        }
    }
}
