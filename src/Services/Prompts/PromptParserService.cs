using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using RepoWeaver.Models;

namespace RepoWeaver.Services;

public interface IPromptParserService
{
    IEnumerable<string> DiscoverVariables(string template);
}

public class PromptParserService : IPromptParserService
{
    // Matches {{VariableName}} or {VariableName}
    private static readonly Regex VariableRegex = new(
        @"\{\{\s*([\w\d_]+)\s*\}\}|\{\s*([\w\d_]+)\s*\}",
        RegexOptions.Compiled
    );

    public IEnumerable<string> DiscoverVariables(string template)
    {
        if (string.IsNullOrWhiteSpace(template))
            return Enumerable.Empty<string>();

        var matches = VariableRegex.Matches(template);
        var variables = new HashSet<string>();

        foreach (Match match in matches)
        {
            // Group 1 is for {{Var}}, Group 2 is for {Var}
            var varName = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
            if (!string.IsNullOrWhiteSpace(varName))
            {
                variables.Add(varName);
            }
        }

        return variables;
    }
}
