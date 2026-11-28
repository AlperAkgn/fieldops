using FieldOps.Application.Tenancy;
using FieldOps.Domain.Catalog;
using FieldOps.Domain.Operations;
using FieldOps.Domain.Organizations;
using FieldOps.Domain.WorkOrderDetails;
using FieldOps.Domain.WorkOrders;
using FieldOps.Infrastructure.Identity;
using FieldOps.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

if (Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Development")
    throw new InvalidOperationException("Use the local portfolio launcher.");

string Required(string key) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } value
    ? value : throw new InvalidOperationException($"Missing local demo setting {key}.");

var connection = new NpgsqlConnectionStringBuilder
{
    Host = "127.0.0.1",
    Port = 5588,
    Database = "fieldops_portfolio",
    Username = "portfolio",
    Password = Required("FIELDOPS_DEMO_DB_PASSWORD")
};
var password = Required("FIELDOPS_DEMO_PASSWORD");
var tenant = new TenantContext();
await using var db = new FieldOpsDbContext(new DbContextOptionsBuilder<FieldOpsDbContext>()
    .UseNpgsql(connection.ConnectionString).Options, tenant);
if (!await db.Database.SqlQuery<bool>($"""
    SELECT coalesce(current_setting('fieldops.seed_environment', true), '') = 'local_portfolio' AS "Value"
    """).SingleAsync())
    throw new InvalidOperationException("The dedicated PostgreSQL demo marker is missing.");

await using var transaction = await db.Database.BeginTransactionAsync();
await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(8075188)");
const string ownerEmail = "owner@relay.example";
if (await db.Users.AnyAsync(user => user.Email == ownerEmail))
{
    Console.WriteLine("Portfolio seed already committed. Existing work is preserved.");
    return;
}
if (await db.Users.AnyAsync() || await db.Organizations.IgnoreQueryFilters().AnyAsync())
    throw new InvalidOperationException("Initial seeding requires an empty portfolio database.");

var now = DateTimeOffset.UtcNow;
var day = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
var org = Organization.Create("Relay Field Services", "UTC", now.AddDays(-5));
var staff = new List<FieldOpsUser>();
var hasher = new PasswordHasher<FieldOpsUser>();
foreach (var (name, email, role) in new[]
{
    ("Alex Vale", ownerEmail, OrganizationRole.OrganizationOwner),
    ("Robin Ash", "dispatch@relay.example", OrganizationRole.Manager),
    ("River Moss", "river@relay.example", OrganizationRole.Technician),
    ("Kit Alder", "kit@relay.example", OrganizationRole.Technician),
    ("Sage Reed", "sage@relay.example", OrganizationRole.Technician)
})
{
    var user = new FieldOpsUser
    {
        Id = Guid.NewGuid(),
        DisplayName = name,
        UserName = email,
        Email = email,
        EmailConfirmed = true,
        NormalizedEmail = email.ToUpperInvariant(),
        NormalizedUserName = email.ToUpperInvariant(),
        SecurityStamp = Guid.NewGuid().ToString("N"),
        CreatedAt = org.CreatedAt
    };
    user.PasswordHash = hasher.HashPassword(user, password);
    db.Users.Add(user);
    db.Add(OrganizationMembership.Create(org.Id, user.Id, role, org.CreatedAt));
    staff.Add(user);
}
tenant.SetValidated(new TenantActor(staff[0].Id, Guid.NewGuid(), org.Id, OrganizationRole.OrganizationOwner));
db.Add(org);
string[] customers = ["Lumen Glassworks", "Aster Cold Storage", "Kite Paper Mill", "Juniper Foundry",
    "Meridian Studio", "Fern Distribution", "Opal Ceramics", "Alder Foods", "Ember Textiles", "Willow Works"];
string[] machines = ["Air handler", "Circulation pump", "Panel enclosure", "Cooling tower", "Conveyor drive"];
var sites = new List<ServiceLocation>();
var assets = new List<Asset>();
var category = AssetCategory.Create(org.Id, "Site equipment", "Maintainable plant equipment.", now);
db.Add(category);
for (int i = 0; i < customers.Length; i++)
{
    var customer = Customer.Create(org.Id, new CustomerDetails(CustomerType.Business, customers[i]), now.AddDays(-5));
    db.Add(customer);
    foreach (var area in (i < 5 ? new[] { "Main plant", "Service annex" } : new[] { "Main plant" }))
    {
        var site = ServiceLocation.Create(org.Id, customer.Id,
            new LocationDetails($"{customers[i]} · {area}", $"{12 + sites.Count} Relay Way", "Aster Vale", "US"), now.AddDays(-5));
        db.Add(site);
        sites.Add(site);
    }
}
for (int i = 0; i < 20; i++)
{
    var site = sites[i % sites.Count];
    var asset = Asset.Create(org.Id, site.CustomerId, site.Id,
        new AssetDetails($"RF-{100 + i}", machines[i % machines.Length], CategoryId: category.Id), now.AddDays(-5));
    assets.Add(asset);
    db.Add(asset);
}
var template = ChecklistTemplate.Create(org.Id, "Service visit inspection", now.AddDays(-5));
db.Add(template);
var items = new[] { ChecklistTemplateItem.Create(template, "Verify equipment identifier", 0, true),
    ChecklistTemplateItem.Create(template, "Record operating temperature", 1, true),
    ChecklistTemplateItem.Create(template, "Inspect mounting and seals", 2, false) };
db.AddRange(items);
string[] titles = ["Review air handler vibration", "Replace pump seal", "Inspect panel cooling",
    "Calibrate cooling tower sensor", "Align conveyor drive", "Confirm fan balancing", "Inspect pump bearing"];
var manager = staff[1].Id;
for (int i = 0; i < titles.Length; i++)
{
    var asset = assets[i];
    var created = day.AddDays(-3).AddHours(i);
    var order = WorkOrder.Create(org.Id, manager, asset.CustomerId, asset.ServiceLocationId, asset.Id,
        titles[i], $"Service visit for {asset.AssetCode} at {sites[i].Name}. Record the inspection before closing.",
        (WorkOrderPriority)(i % 4), created);
    db.Add(order);
    void History(WorkOrderStatus? previous, string action, DateTimeOffset at)
    {
        db.Add(WorkOrderStatusHistory.Create(order, previous, manager, at, null));
        db.Add(AuditLog.Record(org.Id, manager, "work_order", order.Id, action, null, at));
    }
    History(null, "created", created);
    if (i == 0) continue;
    var slot = day.AddDays(i == 5 ? -1 : 0).AddHours(7 + i);
    order.Schedule(order.Version, slot, slot.AddHours(1), created.AddMinutes(1));
    History(WorkOrderStatus.Draft, "scheduled", created.AddMinutes(1));
    if (i == 1) continue;
    var tech = staff[2 + (i - 2) % 3].Id;
    order.Assign(order.Version, created.AddMinutes(2));
    db.Add(WorkOrderAssignment.Create(order, tech, true, manager, created.AddMinutes(2)));
    History(WorkOrderStatus.Scheduled, "assigned", created.AddMinutes(2));
    foreach (var item in items)
    {
        var snapshot = WorkOrderChecklistItem.Snapshot(order.Id, template, item);
        if (i == 5 || (i == 3 && item.Position == 0)) snapshot.SetCompletion(true, tech, created.AddMinutes(4));
        db.Add(snapshot);
    }
    db.Add(WorkOrderComment.Create(org.Id, order.Id, manager, "Use the service entrance. The asset tag is on the inspection panel.",
        CommentVisibility.TechnicianVisible, created.AddMinutes(3)));
    if (i is 2 or 6) continue;
    var started = i == 5 ? slot : now.AddHours(-2);
    order.Execute(WorkOrderAction.Start, order.Version, started);
    History(WorkOrderStatus.Assigned, "started", started);
    if (i == 3) continue;
    var completed = i == 5;
    var at = started.AddMinutes(45);
    order.Execute(completed ? WorkOrderAction.Complete : WorkOrderAction.Pause, order.Version, at);
    History(WorkOrderStatus.InProgress, completed ? "completed" : "paused", at);
}
await db.SaveChangesAsync();
await transaction.CommitAsync();
Console.WriteLine("Committed 1 workspace, 5 members, 10 customers, 15 locations, 20 assets and 7 work orders.");
