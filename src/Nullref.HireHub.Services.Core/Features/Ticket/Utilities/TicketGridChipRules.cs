using Nullref.HireHub.Services.Core.Features.BoardSignals.Models;

namespace Nullref.HireHub.Services.Core.Features.Ticket.Utilities;

/// <summary>
/// The board's four built-in quick filters (Chunk 52e), decided on the server for the pipeline grid (Chunk 59a). The rules are the ones the Angular board applies in the browser
/// (<c>matchesBuiltInChip</c>), so a chip keeps the same tickets on the board and in the grid.
/// </summary>
public static class TicketGridChipRules
{
    /// <summary>True for the chips that are decided from the card signals (everything but My tickets).</summary>
    public static bool NeedsSignals(TicketGridChipConstants chip) => chip != TicketGridChipConstants.MyTickets;

    /// <summary>Whether a ticket (with the signals the board computes for it) is kept by a signal-based chip. My tickets is a plain assignee test and is applied in the query.</summary>
    public static bool Matches(TicketGridChipConstants chip, BoardCardSignalsModel signals, Guid? assignedToUserId, Guid currentUserId) => chip switch
    {
        TicketGridChipConstants.MyTickets => assignedToUserId == currentUserId,
        TicketGridChipConstants.PastTarget => signals.StageTimeState is BoardStageTimeStateConstants.AtTarget or BoardStageTimeStateConstants.Over,
        TicketGridChipConstants.WaitingOnMe => signals.UnreadMessageCount > 0,
        TicketGridChipConstants.FeedbackDue => signals.FeedbackOverdue
            || (signals.FeedbackExpected != null && signals.FeedbackSubmitted != null && signals.FeedbackExpected > signals.FeedbackSubmitted),
        _ => false,
    };
}
