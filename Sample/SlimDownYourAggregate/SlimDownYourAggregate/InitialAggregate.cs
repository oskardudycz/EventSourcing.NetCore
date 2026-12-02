
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlimDownYourAggregate.Initial;

public class ChemicalReaction
{
    public Guid Id { get; private set; }
    public List<ReactionParticipant> Participants { get; }
    public ReactionState State { get; private set; }

    public ChemicalReaction(Guid id, List<ReactionParticipant> participants)
    {
        if (participants.Count < 2)
        {
            throw new ArgumentException("A chemical reaction must have at least two participants.");
        }

        Id = id;
        Participants = participants;
        State = ReactionState.NotStarted;
    }

    public void StartReaction()
    {
        if (State != ReactionState.NotStarted)
        {
            throw new InvalidOperationException("The reaction can be started only if it is in the 'NotStarted' state.");
        }

        State = ReactionState.InProgress;
    }

    public void StopReaction()
    {
        if (State != ReactionState.InProgress)
        {
            throw new InvalidOperationException("The reaction can be stopped only if it is in the 'InProgress' state.");
        }

        if (!IsMoleConservationSatisfied())
        {
            throw new InvalidOperationException("The total number of moles in the reactants must be conserved.");
        }

        State = ReactionState.Completed;
    }

    private bool IsMoleConservationSatisfied()
    {
        var initialMoles = Participants.Where(p => p.Type == ParticipantType.Reactant).Sum(p => p.Moles);
        var finalMoles = Participants.Where(p => p.Type == ParticipantType.Product).Sum(p => p.Moles);

        return Math.Abs(initialMoles - finalMoles) < 1e-6;
    }
}

public enum ReactionState
{
    NotStarted,
    InProgress,
    Completed
}

public class ReactionParticipant(Guid id, string chemicalName, double moles, ParticipantType type)
{
    public Guid Id { get; private set; } = id;
    public string ChemicalName { get; private set; } = chemicalName;
    public double Moles { get; private set; } = moles;
    public ParticipantType Type { get; } = type;

    public void UpdateMoles(double newMoles)
    {
        Moles = newMoles;
    }
}

public enum ParticipantType
{
    Reactant,
    Product
}
