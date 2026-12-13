var builder = DistributedApplication.CreateBuilder(args);

// Infrastructure. Every service owns its database; they only share the server for local convenience.
var postgres = builder.AddPostgres("postgres")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);

var catalogDb = postgres.AddDatabase("catalog-db");
var orderingDb = postgres.AddDatabase("ordering-db");
var inventoryDb = postgres.AddDatabase("inventory-db");
var paymentDb = postgres.AddDatabase("payment-db");
var notificationDb = postgres.AddDatabase("notification-db");

var redis = builder.AddRedis("redis");

var rabbitMq = builder.AddRabbitMQ("rabbitmq")
    .WithManagementPlugin()
    .WithLifetime(ContainerLifetime.Persistent);

// Fixed port: the token issuer URL must be the same for clients and services.
var keycloak = builder.AddKeycloak("keycloak", port: 8080)
    .WithRealmImport("./Realms")
    .WithLifetime(ContainerLifetime.Persistent);

var mailpit = builder.AddMailPit("mailpit");

// Services.
var catalog = builder.AddDotnetProject("catalog-api", "../../Services/Catalog/Catalog.Api/Catalog.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(catalogDb).WaitFor(catalogDb)
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(keycloak).WaitFor(keycloak)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WithEnvironment("Catalog__SeedSampleData", "true");

var basket = builder.AddDotnetProject("basket-api", "../../Services/Basket/Basket.Api/Basket.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(redis).WaitFor(redis)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(keycloak).WaitFor(keycloak)
    .WithReference(catalog);

var ordering = builder.AddDotnetProject("ordering-api", "../../Services/Ordering/Ordering.Api/Ordering.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(orderingDb).WaitFor(orderingDb)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(keycloak).WaitFor(keycloak)
    .WithEnvironment("Database__MigrateOnStartup", "true");

var inventory = builder.AddDotnetProject("inventory-api", "../../Services/Inventory/Inventory.Api/Inventory.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(inventoryDb).WaitFor(inventoryDb)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(keycloak).WaitFor(keycloak)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WithEnvironment("Inventory__InitialStockForNewProducts", "100");

builder.AddDotnetProject("payment-api", "../../Services/Payment/Payment.Api/Payment.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(paymentDb).WaitFor(paymentDb)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithEnvironment("Database__MigrateOnStartup", "true")
    .WithEnvironment("PaymentGateway__TransientFailureRate", "0.1");

builder.AddDotnetProject("notification-api", "../../Services/Notification/Notification.Api/Notification.Api.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(notificationDb).WaitFor(notificationDb)
    .WithReference(rabbitMq).WaitFor(rabbitMq)
    .WithReference(mailpit).WaitFor(mailpit);

builder.AddDotnetProject("gateway", "../../Gateway/Storefront.Gateway/Storefront.Gateway.csproj")
    .WithHttpHealthCheck("/health")
    .WithReference(catalog)
    .WithReference(basket)
    .WithReference(ordering)
    .WithReference(inventory)
    .WithReference(keycloak).WaitFor(keycloak)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();
