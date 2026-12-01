using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Passenger.Unity.Analyzers;

/// <summary>The messages Unity calls on a script by their names, as Unity's scripting reference lists them for MonoBehaviour
/// and ScriptableObject, each with its parameters: what the suppressor (<see cref="UnityMessages"/>) knows a message by, and
/// what completion offers and writes in a script. Compiled into Passenger's extension to Roslyn's server too, so both read
/// this one list.</summary>
public static class UnityScriptMessages
{
    /// <summary>The namespace of Unity's classes a script derives from and of the types its messages are given.</summary>
    public const string Namespace = "UnityEngine";

    /// <summary>MonoBehaviour's messages.</summary>
    public static readonly ImmutableArray<UnityScriptMessage> Behaviours = ImmutableArray.Create(
        new UnityScriptMessage("Awake"),
        new UnityScriptMessage("FixedUpdate"),
        new UnityScriptMessage("LateUpdate"),
        new UnityScriptMessage("OnAnimatorIK", ("int", "layerIndex")),
        new UnityScriptMessage("OnAnimatorMove"),
        new UnityScriptMessage("OnApplicationFocus", ("bool", "hasFocus")),
        new UnityScriptMessage("OnApplicationPause", ("bool", "pauseStatus")),
        new UnityScriptMessage("OnApplicationQuit"),
        new UnityScriptMessage("OnAudioFilterRead", ("float[]", "data"), ("int", "channels")),
        new UnityScriptMessage("OnBecameInvisible"),
        new UnityScriptMessage("OnBecameVisible"),
        new UnityScriptMessage("OnChildRectTransformDimensionsChange"),
        new UnityScriptMessage("OnCollisionEnter", ("Collision", "collision")),
        new UnityScriptMessage("OnCollisionEnter2D", ("Collision2D", "collision")),
        new UnityScriptMessage("OnCollisionExit", ("Collision", "collision")),
        new UnityScriptMessage("OnCollisionExit2D", ("Collision2D", "collision")),
        new UnityScriptMessage("OnCollisionStay", ("Collision", "collision")),
        new UnityScriptMessage("OnCollisionStay2D", ("Collision2D", "collision")),
        new UnityScriptMessage("OnControllerColliderHit", ("ControllerColliderHit", "hit")),
        new UnityScriptMessage("OnDestroy"),
        new UnityScriptMessage("OnDisable"),
        new UnityScriptMessage("OnDrawGizmos"),
        new UnityScriptMessage("OnDrawGizmosSelected"),
        new UnityScriptMessage("OnEnable"),
        new UnityScriptMessage("OnGUI"),
        new UnityScriptMessage("OnJointBreak", ("float", "breakForce")),
        new UnityScriptMessage("OnJointBreak2D", ("Joint2D", "brokenJoint")),
        new UnityScriptMessage("OnMouseDown"),
        new UnityScriptMessage("OnMouseDrag"),
        new UnityScriptMessage("OnMouseEnter"),
        new UnityScriptMessage("OnMouseExit"),
        new UnityScriptMessage("OnMouseOver"),
        new UnityScriptMessage("OnMouseUp"),
        new UnityScriptMessage("OnMouseUpAsButton"),
        new UnityScriptMessage("OnParticleCollision", ("GameObject", "other")),
        new UnityScriptMessage("OnParticleSystemStopped"),
        new UnityScriptMessage("OnParticleTrigger"),
        new UnityScriptMessage("OnParticleUpdateJobScheduled"),
        new UnityScriptMessage("OnPostRender"),
        new UnityScriptMessage("OnPreCull"),
        new UnityScriptMessage("OnPreRender"),
        new UnityScriptMessage("OnRenderImage", ("RenderTexture", "source"), ("RenderTexture", "destination")),
        new UnityScriptMessage("OnRenderObject"),
        new UnityScriptMessage("OnTransformChildrenChanged"),
        new UnityScriptMessage("OnTransformParentChanged"),
        new UnityScriptMessage("OnTriggerEnter", ("Collider", "other")),
        new UnityScriptMessage("OnTriggerEnter2D", ("Collider2D", "other")),
        new UnityScriptMessage("OnTriggerExit", ("Collider", "other")),
        new UnityScriptMessage("OnTriggerExit2D", ("Collider2D", "other")),
        new UnityScriptMessage("OnTriggerStay", ("Collider", "other")),
        new UnityScriptMessage("OnTriggerStay2D", ("Collider2D", "other")),
        new UnityScriptMessage("OnValidate"),
        new UnityScriptMessage("OnWillRenderObject"),
        new UnityScriptMessage("Reset"),
        new UnityScriptMessage("Start"),
        new UnityScriptMessage("Update"));

    /// <summary>ScriptableObject's messages.</summary>
    public static readonly ImmutableArray<UnityScriptMessage> Scriptables = ImmutableArray.Create(
        new UnityScriptMessage("Awake"),
        new UnityScriptMessage("OnDestroy"),
        new UnityScriptMessage("OnDisable"),
        new UnityScriptMessage("OnEnable"),
        new UnityScriptMessage("OnValidate"),
        new UnityScriptMessage("Reset"));

    /// <summary>The messages Unity calls on a class: MonoBehaviour's or ScriptableObject's, whichever it derives from first;
    /// none for a class deriving from neither.</summary>
    public static ImmutableArray<UnityScriptMessage> Of(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type.BaseType; at is not null; at = at.BaseType)
        {
            if (at.ContainingNamespace is { Name: Namespace, ContainingNamespace.IsGlobalNamespace: true })
            {
                switch (at.Name)
                {
                    case "MonoBehaviour":
                        return Behaviours;
                    case "ScriptableObject":
                        return Scriptables;
                }
            }
        }
        return ImmutableArray<UnityScriptMessage>.Empty;
    }
}

/// <summary>One of Unity's messages: its name, and its parameters, each a type (C#'s own, lower case, or UnityEngine's) and a name.</summary>
public sealed class UnityScriptMessage
{
    public UnityScriptMessage(string name, params (string Type, string Name)[] parameters)
    {
        Name = name;
        Parameters = ImmutableArray.Create(parameters);
    }

    public string Name { get; }

    public ImmutableArray<(string Type, string Name)> Parameters { get; }

    /// <summary>Whether a parameter's type is UnityEngine's, named as it is there, rather than C#'s own.</summary>
    public static bool IsUnitys(string type) => type.Length > 0 && char.IsUpper(type[0]);
}
