---
name: ef-core-testing
description: Makes the PI-Agent a world-class expert in Entity Framework Core (EF Core 8/9/10) testing with IDbContextFactory
location: .pi/skills/ef-core-testing/SKILL.md 
---

# EF Core Testing with IDbContextFactory

## Purpose

This skill ensures all Entity Framework Core integration tests accurately reflect production behavior when using `IDbContextFactory<TContext>`.

The primary goal is to eliminate hidden bugs caused by long-lived `DbContext` instances, stale tracked entities, and incorrect assumptions about EF Core's change tracker.

---

# Core Philosophy

**Every database interaction should use a fresh DbContext.**

The production application creates a new DbContext for every service operation.

Tests must do the same.

Never assume entities loaded before a service call remain synchronized afterwards.

---

# Golden Rules

## Rule 1 — Never reuse a DbContext after calling a service

Incorrect:

```csharp
await using var db = await factory.CreateDbContextAsync();

var project = await db.Projects.FirstAsync();

await service.UpdateProject(...);

// WRONG
Assert.Equal("New Name", project.Name);
```

The entity is still being tracked by the old context.

It will not magically refresh.

---

## Rule 2 — Arrange, Act and Assert use separate contexts

Correct pattern:

```csharp
Guid projectId;

await using (var db = await factory.CreateDbContextAsync())
{
    projectId = (await db.Projects.FirstAsync()).Id;
}

await service.UpdateProject(projectId);

await using (var db = await factory.CreateDbContextAsync())
{
    var project = await db.Projects.FirstAsync(x => x.Id == projectId);

    Assert.Equal("Updated", project.Name);
}
```

This exactly matches production behavior.

---

## Rule 3 — Never verify using tracked entities

Bad:

```csharp
var entity = await db.Entities.FirstAsync();

await service.Update(...);

Assert.Equal(..., entity.Name);
```

Good:

```csharp
await using var verifyDb = await factory.CreateDbContextAsync();

var entity = await verifyDb.Entities.FirstAsync();

Assert.Equal(..., entity.Name);
```

---

## Rule 4 — Seed using a fresh context

Seed data should also use a fresh context.

```csharp
await using var db = await factory.CreateDbContextAsync();

db.Projects.Add(project);

await db.SaveChangesAsync();
```

Never keep the seeding DbContext alive.

---

## Rule 5 — Never call Update() for tracked entities

If an entity was loaded using:

```csharp
.Include(...)
.FirstAsync(...)
```

then it is already tracked.

Update it directly.

Never call:

```csharp
db.Update(entity);
db.Attach(entity);
```

unless the entity is detached.

---

## Rule 6 — Verify relationships with a new context

Whenever testing navigation collections:

```csharp
await using var db = await factory.CreateDbContextAsync();

var entity = await db.IssueConfigurations
    .Include(x => x.Sources)
    .Include(x => x.Filters)
    .FirstAsync();
```

Never reuse the context used for updating.

---

## Rule 7 — Avoid ChangeTracker.Clear() in tests

If you need

```csharp
db.ChangeTracker.Clear();
```

inside a test,

you're probably using the wrong DbContext.

Prefer creating a new context instead.

---

## Rule 8 — Services own their DbContext

Service methods should always create their own DbContext.

Example:

```csharp
await using var db = await _dbFactory.CreateDbContextAsync();
```

Tests should never attempt to share that context.

---

# Recommended Test Structure

Every integration test should follow this structure:

```
Arrange
    create context
    seed / fetch ids

Dispose Arrange Context

Act
    call service

Assert
    create NEW context
    verify database state

Dispose Assert Context
```

---

# Helper Methods

Prefer helper methods over manually creating contexts repeatedly.

Example:

```csharp
public async Task<T> UsingDb<T>(
    Func<RepoWeaverDbContext, Task<T>> action)
{
    await using var db = await DbFactory.CreateDbContextAsync();
    return await action(db);
}

public async Task UsingDb(
    Func<RepoWeaverDbContext, Task> action)
{
    await using var db = await DbFactory.CreateDbContextAsync();
    await action(db);
}
```

Usage:

```csharp
var projectId = await _testDb.UsingDb(async db =>
    (await db.Projects.FirstAsync()).Id);

await _service.UpdateProjectAsync(projectId);

await _testDb.UsingDb(async db =>
{
    var project = await db.Projects.FirstAsync(x => x.Id == projectId);

    Assert.Equal("Updated", project.Name);
});
```

---

# Common Mistakes

❌ Reusing the Arrange DbContext for assertions.

❌ Expecting tracked entities to refresh automatically.

❌ Calling Attach() on already tracked entities.

❌ Calling Update() after loading entities.

❌ Using ChangeTracker.Clear() as a workaround.

❌ Sharing DbContext between services.

---

# PI-Agent Checklist

Before modifying or writing EF Core tests, verify:

* Does every Arrange use its own DbContext?
* Does every Assert use a fresh DbContext?
* Is no DbContext reused after a service call?
* Are assertions performed against freshly queried entities?
* Are navigation collections reloaded using Include()?
* Are services creating their own DbContext via IDbContextFactory?
* Does the test mirror production DbContext lifetimes?

If any answer is **No**, refactor the test before proceeding.

