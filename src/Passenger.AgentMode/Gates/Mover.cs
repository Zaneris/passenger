namespace Passenger.AgentMode.Gates;

/// <summary>Who asks for an issue to move: the person, an agent doing its own work, Passenger itself (its lander), or the
/// orchestrator, which hands issues out, reviews what comes back and, as the issue's level lets it, approves and lands.</summary>
public enum Mover
{
    Person,
    Agent,
    Passenger,
    Orchestrator,
}
