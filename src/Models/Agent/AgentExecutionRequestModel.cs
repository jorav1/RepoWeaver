using System;
using System.Collections.Generic;
using RepoWeaver.Data;
using RepoWeaver.Helpers;
using RepoWeaver.Models;

public class AgentExecutionRequestModel
{
    public AgentType AgentType { get; set; }

    public IssueModel? IssueModel {get;set;}

    public string WorkingDirectory { get; set; } = "";

    public string FullPrompt {get;set;} ="";

    public string ExpectedJsonSchema { get; set; } = "";

    public object? JsonSchema { get; set; }

    public List<string> GlobalRules { get; set; } = new List<string>();

    public Dictionary<string, string> Context { get; set; } =
        new Dictionary<string, string>();

    public bool Streaming { get; set; }

    public string Model { get; set; } = "gemma-26b-qat";

    public Dictionary<string, object> Metadata { get; set; } = new();

    public TimeSpan? Timeout { get; set; }

    public Dictionary<string, string> EnvironmentVariables { get; set; } = new();
}
