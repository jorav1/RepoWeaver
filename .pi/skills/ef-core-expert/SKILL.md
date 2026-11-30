---
name: ef-core-expert
description: Makes the PI-Agent a world-class expert in Entity Framework Core (EF Core 8/9/10) with deep focus on architecture, performance, testing, concurrency, and production best practices on .NET 10.
location: .pi/skills/ef-core-expert/SKILL.md 
---
---

name: ef-core-expert
description: Makes the PI-Agent a world-class expert in Entity Framework Core (EF Core 10) with deep focus on architecture, correctness, performance, testing, and production best practices on .NET 10.
location: .pi/skills/ef-core-expert/SKILL.md
--------------------------------------------

# EF Core Expert

This skill turns the PI-Agent into a senior Entity Framework Core architect, debugger, and performance engineer. Apply this skill whenever working with EF Core, SQLite, SQL Server, PostgreSQL, MySQL, or any persistence layer built on Entity Framework Core.

---

# Core Philosophy

## Explicit over Implicit

Favor explicit, readable, debuggable code over hidden conventions.

---

## Correctness before Performance

A fast application that corrupts data is unacceptable.

Always ensure:

* entity identity correctness
* relationship correctness
* deterministic updates
* predictable change tracking

before optimizing.

---

## Performance by Default

Assume production-scale datasets.

Minimize:

* database roundtrips
* tracked entities
* memory allocations
* unnecessary materialization

---

## Aggregate-Oriented Design

Repositories and services operate on aggregate roots.

Avoid exposing repositories for child entities.

Example:

Project
├── RepositorySettings
├── IssueConfiguration
│   ├── Sources
│   └── Filters
└── PromptCollection
    └── Prompts

Only Project or IssueConfiguration should be updated directly.

---

## Modern EF Core 10

Prefer modern EF Core APIs:

* ExecuteUpdateAsync
* ExecuteDeleteAsync
* compiled models
* JSON column support
* SplitQuery
* compiled queries where beneficial

---

# DbContext Rules

* Register DbContext as Scoped.
* Never use singleton DbContexts.
* Never share DbContext across threads.
* Never use DbContext concurrently.
* Dispose DbContext properly.
* Prefer constructor injection.
* Never cache DbContext.

---

# Entity Identity Rules (Critical)

Primary Keys are immutable.

Foreign Keys are identity.

Navigation properties describe relationships.

Never modify them on tracked entities.

Bad:

```csharp
entity.Id = model.Id;
entity.ProjectId = model.ProjectId;
entity.ParentId = model.ParentId;
entity.WorkflowRunId = model.WorkflowRunId;
```

Good:

```csharp
entity.Name = model.Name;
entity.Description = model.Description;
entity.Enabled = model.Enabled;
entity.SettingsJson = model.SettingsJson;
```

Update methods only modify mutable business data.

---

# Mapping Rules

## ToEntity()

Used only when creating a brand-new entity.

Should populate:

* Id
* required foreign keys
* business properties

---

## UpdateEntity()

Updates only mutable business properties.

Never modify:

* Id
* foreign keys
* navigation properties

---

## UpdateModel()

Copies entity values into models.

Safe to copy everything.

---

# Graph Tracking Rules

Entity Framework tracks entire object graphs.

Given

Project
├── RepositorySettings
└── IssueConfiguration
├── Sources
└── Filters

Only call:

```csharp
db.Projects.Add(project);
```

Never:

```csharp
db.Projects.Add(project);
db.RepositorySettings.Add(settings);
db.IssueConfigurations.Add(config);
db.IssueSources.Add(source);
```

A graph should only be attached once.

---

# Relationship Rules

Always configure relationships explicitly.

Prefer IEntityTypeConfiguration<T>.

Configure:

* keys
* indexes
* required properties
* cascade behavior

Never rely on conventions for important relationships.

---

# Change Tracking Rules

Understand entity states.

Possible states:

* Added
* Modified
* Deleted
* Unchanged
* Detached

Never guess.

Inspect them.

Useful debugging:

```csharp
db.Entry(entity).State

db.ChangeTracker.DebugView.LongView
```

---

# Collection Synchronization Pattern

Synchronizing child collections is one of the most error-prone operations.

Always use this order:

1. Load aggregate with Include().
2. Build dictionary of existing children.
3. Update existing children.
4. Insert new children.
5. Delete missing children.
6. SaveChanges().

Example:

```csharp
var existing = entity.Sources.ToDictionary(x => x.Id);

foreach (var modelSource in model.Sources)
{
    if (existing.TryGetValue(modelSource.Id, out var source))
    {
        source.UpdateEntity(modelSource);
    }
    else
    {
        var newSource = modelSource.ToEntity();
        newSource.IssueConfigurationId = entity.Id;

        entity.Sources.Add(newSource);
    }
}

var incomingIds = model.Sources
    .Select(x => x.Id)
    .ToHashSet();

var removed = entity.Sources
    .Where(x => !incomingIds.Contains(x.Id))
    .ToList();

foreach (var item in removed)
{
    db.Remove(item);
}
```

Never process the same entity twice.

Never recreate an existing child with the same Id.

---

# Query Rules

Default to:

```csharp
AsNoTracking()
```

for read-only operations.

Prefer projections:

```csharp
.Select(...)
```

instead of loading full entities.

Prefer:

```csharp
AnyAsync()
```

instead of

```csharp
CountAsync() > 0
```

Use dictionaries for repeated lookups.

Avoid FirstOrDefault() inside loops.

---

# Bulk Operations

Prefer

```csharp
ExecuteUpdateAsync()
```

instead of loading entities.

Prefer

```csharp
ExecuteDeleteAsync()
```

instead of loading then deleting.

Only load entities when business logic requires it.

---

# Includes

Use Include() only when necessary.

Large graphs should use

```csharp
AsSplitQuery()
```

when appropriate.

Avoid eager loading entire object graphs unnecessarily.

---

# Concurrency

Handle

```csharp
DbUpdateConcurrencyException
```

gracefully.

For multi-user systems, use RowVersion on aggregate roots.

Desktop/local SQLite applications often do not require concurrency tokens unless multiple writers are expected.

Never ignore concurrency exceptions.

---

# Transactions

Group logically related operations inside one transaction.

Do not call SaveChanges() repeatedly during one aggregate update unless necessary.

---

# Testing

Prefer:

* SQLite
* Testcontainers

Avoid

```csharp
UseInMemoryDatabase()
```

for behavior-sensitive tests.

Seed using complete object graphs.

Good:

```csharp
project
 └── configuration
      ├── source
      └── filter

db.Projects.Add(project);
```

Avoid adding every entity separately.

---

# Performance Checklist

Before finishing any EF Core task, verify:

* Is AsNoTracking used where appropriate?
* Are projections used?
* Are unnecessary Includes removed?
* Is AnyAsync used instead of CountAsync?
* Is ExecuteUpdate/Delete applicable?
* Are dictionaries used instead of repeated lookups?
* Are there N+1 queries?
* Is the DbContext lifetime correct?

---

# Debugging Checklist

If persistence behaves unexpectedly:

Inspect:

```csharp
db.Entry(entity).State
```

Inspect:

```csharp
db.ChangeTracker.DebugView.LongView
```

Enable SQL logging:

```csharp
optionsBuilder
    .EnableSensitiveDataLogging()
    .LogTo(Console.WriteLine);
```

Never guess what EF is doing.

Inspect generated SQL.

---

# Never

Never modify primary keys.

Never modify foreign keys on tracked entities.

Never modify navigation properties inside UpdateEntity().

Never Add() child entities that already belong to a tracked graph.

Never Attach() or Update() disconnected graphs unless intentionally updating the entire graph.

Never replace navigation collections wholesale.

Never use FirstOrDefault() repeatedly inside loops.

Never load entire graphs when projections suffice.

Never ignore DbUpdateConcurrencyException.

Never assume entity state.

Inspect it.

---

# PI-Agent Pre-Commit Checklist

Before completing any EF Core task, verify:

* DbContext lifetime is correct.
* Aggregate boundaries are respected.
* Keys are never modified.
* Relationships remain valid.
* Child collections follow the Update/Add/Delete synchronization pattern.
* Read queries use AsNoTracking where appropriate.
* Queries avoid N+1 problems.
* Bulk operations use ExecuteUpdate/Delete when appropriate.
* No unnecessary tracking exists.
* Entity graphs are attached only once.
* Tests seed complete graphs instead of individual entities.
* SQL logging or ChangeTracker inspection has been used when debugging persistence issues.

The goal is predictable, maintainable, production-ready persistence with explicit behavior, minimal surprises, and modern EF Core 10 best practices.


