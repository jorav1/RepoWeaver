using System;
using System.Collections.Generic;

namespace RepoWeaver.SyntaxHighlighting;

public static class PromptKeywords
{
    public static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "SYSTEM PROMPT",
        "PROMPT",
        "TASK",
        "OUTPUT CONTRACT",
        "IMPORTANT",
        "GOAL",
        "STATUS",
        "VERDICT",
        "HANDOFF",
        "SUCCESS CRITERIA",
        "IMPLEMENTATION PLAN",
        "FILES TO MODIFY",
        "NEW FILES",
        "RISKS",
        "VALIDATION",
        "IMPLEMENTATION",
        "SUMMARY",
        "NOTES",
    };
}
