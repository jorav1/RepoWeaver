namespace RepoWeaver.Models;

public enum PromptRole
{
    Planner,
    Worker,
    Reviewer,
    Documenter,
    Architect,
    Debugger,
    SecurityReviewer,
    Researcher,
    Custom, // For "unlimited" roles support if needed, though the plan says adding a role shouldn't require migration.
    // If we use string in DB, it's even better. Let's stick to enum for now as requested by the plan's "PromptRole enum".
}

public enum PromptVariableType
{
    UserEditable,
    SystemGenerated,
    Runtime,
    Computed,
    Repository,
    Issue,
    Connection,
    AI,
    Environment,
    Secret,
    Image,
}
