using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using RepoWeaver.Models;

namespace RepoWeaver.Services.Hover;

public interface IMarkdownHoverService
{
    /// <summary>
    /// Initializes the hover service for a specific text editor.
    /// </summary>
    /// <param name="editor">The text editor instance.</param>
    /// <param name="variables">The collection of variables to look up.</param>
    void Initialize(
        AvaloniaEdit.TextEditor editor,
        IEnumerable<PromptVariableDefinitionModel> variables
    );

    /// <summary>
    /// Updates the available variables for lookup.
    /// </summary>
    /// <param name="variables">The updated collection of variables.</param>
    void UpdateVariables(IEnumerable<PromptVariableDefinitionModel> variables);
}
