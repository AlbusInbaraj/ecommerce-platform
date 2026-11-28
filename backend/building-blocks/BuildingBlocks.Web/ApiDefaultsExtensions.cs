using System.Reflection;
using System.Text.Json.Serialization;
using Asp.Versioning;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scalar.AspNetCore;

namespace BuildingBlocks.Web;

/// <summary>Defaults for HTTP API services: JSON, URL-segment versioning, OpenAPI + Scalar, FluentValidation.</summary>
public static class ApiDefaultsExtensions
{
    public static WebApplicationBuilder AddApiDefaults(this WebApplicationBuilder builder, params Assembly[] validatorAssemblies)
    {
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        builder.Services
            .AddApiVersioning(o =>
            {
                o.DefaultApiVersion = new ApiVersion(1, 0);
                o.ApiVersionReader = new UrlSegmentApiVersionReader();
                o.ReportApiVersions = true;
            })
            .AddApiExplorer(o =>
            {
                o.GroupNameFormat = "'v'VVV";
                o.SubstituteApiVersionInUrl = true;
            })
            .AddOpenApi(); // one OpenAPI document per API version (v1, v2, ...)

        foreach (var assembly in validatorAssemblies)
        {
            builder.Services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        }

        return builder;
    }

    /// <summary>Route group for <c>/api/v1</c>. Every endpoint is mapped under a versioned group.</summary>
    public static RouteGroupBuilder MapApiV1(this WebApplication app)
    {
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        return app.MapGroup("/api/v{version:apiVersion}").WithApiVersionSet(versionSet).MapToApiVersion(1, 0);
    }

    /// <summary>OpenAPI document and Scalar UI, only when enabled (Development and local k3d).</summary>
    public static WebApplication MapApiDocs(this WebApplication app)
    {
        if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
        {
            app.MapOpenApi().WithDocumentPerVersion();
            app.MapScalarApiReference();
        }

        return app;
    }
}
