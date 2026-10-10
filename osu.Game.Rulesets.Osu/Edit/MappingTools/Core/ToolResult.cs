// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

namespace osu.Game.Rulesets.Osu.Edit.MappingTools.Core
{
    /// <summary>
    /// Represents the immutable typed outcome of a mapping tool execution.
    /// Follows the Result pattern, eliminating exception-driven workflow control.
    /// </summary>
    public readonly record struct ToolResult
    {
        public bool IsSuccess { get; init; }
        public string Message { get; init; }

        private ToolResult(bool isSuccess, string message)
        {
            IsSuccess = isSuccess;
            Message = message;
        }

        public static ToolResult Success(string message) => new(true, message);
        public static ToolResult Failure(string message) => new(false, message);
        public static ToolResult NoOp(string message = "No changes applied.") => new(true, message);

        /// <summary>
        /// Posts this result as an in-game notification via <paramref name="context"/>.
        /// </summary>
        public ToolResult PostNotification(IToolContext context)
        {
            if (!string.IsNullOrWhiteSpace(Message))
                context.Notify(Message, error: !IsSuccess);

            return this;
        }
    }
}
