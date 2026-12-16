using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Sequis.Insurance.Application.DTOs;

namespace Sequis.Insurance.IntegrationTests;

/// <summary>Small helpers shared by the integration test classes.</summary>
internal static class TestSupport
{
    // A real 1x1 transparent PNG.
    public static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==");

    // A real 1x1 JPEG.
    public static readonly byte[] OnePixelJpeg = Convert.FromBase64String(
        "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwc" +
        "KDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAABAAEBAREA/8QAFAABAAAAAAAAAAAAAAAAAAAACf/EABQQAQAAAAAAAAAA" +
        "AAAAAAAAAAD/2gAIAQEAAD8AKp//2Q==");

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsync(url, JsonContent.Create(body));

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsync(url, JsonContent.Create(body));

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response)
    {
        var value = await response.Content.ReadFromJsonAsync<T>();
        Assert.NotNull(value);
        return value!;
    }

    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        var raw = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(raw);
        return document.RootElement.Clone();
    }

    public static async Task<string> ReadRawAsync(this HttpResponseMessage response) =>
        await response.Content.ReadAsStringAsync();

    /// <summary>Builds a multipart body with a single <c>file</c> part.</summary>
    public static MultipartFormDataContent ImageForm(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var form = new MultipartFormDataContent();
        form.Add(file, "file", fileName);
        return form;
    }

    /// <summary>Asserts the response is an RFC 7807 problem document with the expected status.</summary>
    public static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, int expectedStatus)
    {
        Assert.Equal(expectedStatus, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var json = await response.ReadJsonAsync();
        Assert.Equal(expectedStatus, json.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("title").GetString()));
        return json;
    }

    /// <summary>Asserts an RFC 7807 validation problem and returns the <c>errors</c> object.</summary>
    public static async Task<JsonElement> AssertValidationProblemAsync(HttpResponseMessage response, string expectedField)
    {
        var json = await AssertProblemAsync(response, StatusCodes.Status400BadRequest);

        Assert.True(json.TryGetProperty("errors", out var errors), "ProblemDetails must contain an 'errors' object.");
        Assert.True(errors.TryGetProperty(expectedField, out var messages),
            $"Expected a validation error for '{expectedField}'.");

        var texts = messages.EnumerateArray().Select(x => x.GetString()).ToArray();
        Assert.NotEmpty(texts);
        Assert.All(texts, text => Assert.False(string.IsNullOrWhiteSpace(text)));

        return errors;
    }

    /// <summary>Creates an application through the API and returns the created resource.</summary>
    public static async Task<ApplicationResponse> CreateApplicationAsync(
        HttpClient client,
        string? applicationNumber = null,
        string customerName = "Budi Santoso",
        string productCode = "LIFE-01",
        decimal premium = 1250.50m)
    {
        using var response = await client.PostJsonAsync("/api/applications", new CreateApplicationRequest(applicationNumber ?? ApiFactory.NewApplicationNumber(), customerName, productCode, premium));

        Assert.Equal(StatusCodes.Status201Created, (int)response.StatusCode);
        return await response.ReadAsync<ApplicationResponse>();
    }
}
