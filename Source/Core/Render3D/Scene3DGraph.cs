using System.Numerics;

namespace MicroSugar.Mxui.Rendering.ThreeD;

/// <summary>Stable unique identity for a node inside a Scene3DGraph.</summary>
public readonly struct SceneNodeId(long value) : IEquatable<SceneNodeId>, IComparable<SceneNodeId>
{
    public static SceneNodeId None => default;
    public long Value { get; } = value;
    public bool IsValid => Value > 0;
    public bool Equals(SceneNodeId other) => Value == other.Value;
    public int CompareTo(SceneNodeId other) => Value.CompareTo(other.Value);
    public override bool Equals(object? obj) => obj is SceneNodeId other && Equals(other);
    public override int GetHashCode() => Value.GetHashCode();
    public override string ToString() => Value == 0 ? "None" : "#" + Value;
    public static bool operator ==(SceneNodeId a, SceneNodeId b) => a.Value == b.Value;
    public static bool operator !=(SceneNodeId a, SceneNodeId b) => a.Value != b.Value;
}

/// <summary>Hierarchical scene node with double-precision local/world transforms, incremental dirty propagation,
/// visibility/layer masks, stable identity, and attachable render primitives.</summary>
public sealed class Scene3DNode
{
    private readonly List<Scene3DNode> _children = new();
    private Dictionary<string, string>? _metadata;
    private string _name;
    private Vector3d _position = Vector3d.Zero;
    private Quaterniond _rotation = Quaterniond.Identity;
    private Vector3d _scale = Vector3d.One;
    private Matrix4x4d? _explicitLocalMatrix;
    private Matrix4x4d _localMatrix = Matrix4x4d.Identity;
    private Matrix4x4d _worldMatrix = Matrix4x4d.Identity;
    private bool _localDirty;
    private bool _worldDirty = true;
    private bool _isVisible = true;
    private bool _effectivelyVisible = true;
    private bool _visibilityDirty = true;
    private uint _layerMask = 1u;
    private bool _includeInSceneBounds = true;
    private int _renderOrder;
    private bool _isPickable = true;
    private bool _isSelected;
    private bool _isHighlighted;
    private Mesh3DContent? _mesh;
    private Geometry3D? _geometry;
    private Material3D? _material;
    private InstancedMesh3D? _instancedMesh;
    private LinePrimitive3D? _lines;
    private PointPrimitive3D? _points;
    private Bounds3Dd? _cachedLocalBounds;
    private bool _localBoundsDirty = true;
    private Bounds3Dd? _cachedWorldBounds;
    private bool _worldBoundsDirty = true;

    internal Scene3DNode(Scene3DGraph owner, SceneNodeId id, string name)
    {
        Owner = owner;
        Id = id;
        _name = string.IsNullOrWhiteSpace(name) ? "Node-" + id.Value : name;
    }

    public SceneNodeId Id { get; }
    public Scene3DGraph? Owner { get; internal set; }
    public Scene3DNode? Parent { get; internal set; }
    public IReadOnlyList<Scene3DNode> Children => _children;

    public string Name
    {
        get => _name;
        set
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException("Node name cannot be empty.", nameof(value));
            if (_name == value) return;
            _name = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    public Vector3d Position
    {
        get => _position;
        set
        {
            if (!value.IsFinite) throw new ArgumentOutOfRangeException(nameof(value));
            if (_explicitLocalMatrix is null && _position == value) return;
            _position = value;
            _explicitLocalMatrix = null;
            MarkTransformDirty();
        }
    }

    public Quaterniond Rotation
    {
        get => _rotation;
        set
        {
            if (!value.IsFinite || value.LengthSquared < 1e-24) throw new ArgumentOutOfRangeException(nameof(value));
            var normalized = Quaterniond.Normalize(value);
            if (_explicitLocalMatrix is null && _rotation == normalized) return;
            _rotation = normalized;
            _explicitLocalMatrix = null;
            MarkTransformDirty();
        }
    }

    public Vector3d Scale
    {
        get => _scale;
        set
        {
            if (!value.IsFinite || value.X == 0 || value.Y == 0 || value.Z == 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Scale components must be finite and non-zero.");
            if (_explicitLocalMatrix is null && _scale == value) return;
            _scale = value;
            _explicitLocalMatrix = null;
            MarkTransformDirty();
        }
    }

    public void SetTrs(Vector3d position, Quaterniond rotation, Vector3d scale)
    {
        if (!position.IsFinite) throw new ArgumentOutOfRangeException(nameof(position));
        if (!rotation.IsFinite || rotation.LengthSquared < 1e-24) throw new ArgumentOutOfRangeException(nameof(rotation));
        if (!scale.IsFinite || scale.X == 0 || scale.Y == 0 || scale.Z == 0) throw new ArgumentOutOfRangeException(nameof(scale));
        var normalized = Quaterniond.Normalize(rotation);
        if (_explicitLocalMatrix is null && _position == position && _rotation == normalized && _scale == scale) return;
        _position = position;
        _rotation = normalized;
        _scale = scale;
        _explicitLocalMatrix = null;
        MarkTransformDirty();
    }

    public Matrix4x4d LocalMatrix
    {
        get
        {
            if (_localDirty)
            {
                _localMatrix = _explicitLocalMatrix ?? Matrix4x4d.CreateTrs(_position, _rotation, _scale);
                _localDirty = false;
            }
            return _localMatrix;
        }
        set
        {
            if (!value.IsAffine || !Matrix4x4d.TryInvert(value, out _))
                throw new ArgumentOutOfRangeException(nameof(value), "LocalMatrix must be a finite invertible affine matrix.");
            if (_explicitLocalMatrix is { } existing && existing == value) return;
            _explicitLocalMatrix = value;
            _localMatrix = value;
            _localDirty = false;
            MarkTransformDirty();
        }
    }

    public Matrix4x4d WorldMatrix
    {
        get
        {
            EnsureWorldTransform();
            return _worldMatrix;
        }
    }

    internal bool IsWorldDirty => _worldDirty;

    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            if (_isVisible == value) return;
            _isVisible = value;
            MarkVisibilityDirty();
        }
    }

    public bool IsEffectivelyVisible
    {
        get
        {
            EnsureVisibility();
            return _effectivelyVisible;
        }
    }

    public uint LayerMask
    {
        get => _layerMask;
        set
        {
            if (_layerMask == value) return;
            _layerMask = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    /// <summary>When false, this node and its descendants are excluded from <see cref="Scene3DGraph.TryGetFitBounds"/>
    /// while remaining visible and included in <see cref="Scene3DGraph.TryGetWorldBounds"/>.</summary>
    public bool IncludeInSceneBounds
    {
        get => _includeInSceneBounds;
        set
        {
            if (_includeInSceneBounds == value) return;
            _includeInSceneBounds = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    /// <summary>Explicit draw order for transparent meshes (and instanced batches), ascending.
    /// Does not inherit to child nodes. Default is 0, preserving far-to-near sorting within the same order.
    /// Ordinary meshes and instanced meshes are submitted in separate passes and do not interleave.</summary>
    public int RenderOrder
    {
        get => _renderOrder;
        set
        {
            if (_renderOrder == value) return;
            _renderOrder = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    public bool IsPickable
    {
        get => _isPickable;
        set
        {
            if (_isPickable == value) return;
            _isPickable = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    public bool IsHighlighted
    {
        get => _isHighlighted;
        set
        {
            if (_isHighlighted == value) return;
            _isHighlighted = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    public Mesh3DContent? Mesh
    {
        get => _mesh;
        set
        {
            if (ReferenceEquals(_mesh, value)) return;
            _mesh = value;
            InvalidateBounds();
        }
    }

    public Geometry3D? Geometry
    {
        get => _geometry;
        set
        {
            if (ReferenceEquals(_geometry, value)) return;
            _geometry = value;
            InvalidateBounds();
        }
    }

    public Material3D? Material
    {
        get => _material;
        set
        {
            if (ReferenceEquals(_material, value)) return;
            _material = value;
            Owner?.NotifyChanged(structure: false, transform: false);
        }
    }

    public InstancedMesh3D? InstancedMesh
    {
        get => _instancedMesh;
        set
        {
            if (ReferenceEquals(_instancedMesh, value)) return;
            _instancedMesh = value;
            InvalidateBounds();
        }
    }

    public LinePrimitive3D? Lines
    {
        get => _lines;
        set
        {
            if (ReferenceEquals(_lines, value)) return;
            _lines = value;
            InvalidateBounds();
        }
    }

    public PointPrimitive3D? Points
    {
        get => _points;
        set
        {
            if (ReferenceEquals(_points, value)) return;
            _points = value;
            InvalidateBounds();
        }
    }

    public bool HasRenderablePayload =>
        _mesh is not null || _geometry is not null || _instancedMesh is not null || _lines is not null || _points is not null;

    public void SetMetadata(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Metadata key is required.", nameof(key));
        _metadata ??= new(StringComparer.Ordinal);
        _metadata[key] = value ?? string.Empty;
    }

    public bool TryGetMetadata(string key, out string? value)
    {
        if (_metadata is not null && _metadata.TryGetValue(key, out var found))
        {
            value = found;
            return true;
        }
        value = null;
        return false;
    }

    public IReadOnlyDictionary<string, string>? Metadata => _metadata;

    public bool TryGetLocalBounds(out Bounds3Dd bounds)
    {
        if (!_localBoundsDirty && _instancedMesh is null)
        {
            if (_cachedLocalBounds is { } c) { bounds = c; return true; }
            bounds = default;
            return false;
        }
        var any = false;
        Bounds3Dd acc = default;
        if (_mesh is not null && ModelGeometry3D.TryGetBounds(_mesh, out var meshBounds))
        {
            acc = Bounds3Dd.FromBounds3D(meshBounds);
            any = true;
        }
        if (_geometry is not null)
        {
            acc = any ? acc.Union(_geometry.LocalBounds) : _geometry.LocalBounds;
            any = true;
        }
        if (_instancedMesh is not null && _instancedMesh.TryGetLocalBounds(out var instBounds))
        {
            acc = any ? acc.Union(instBounds) : instBounds;
            any = true;
        }
        if (_lines is not null)
        {
            acc = any ? acc.Union(_lines.LocalBounds) : _lines.LocalBounds;
            any = true;
        }
        if (_points is not null)
        {
            acc = any ? acc.Union(_points.LocalBounds) : _points.LocalBounds;
            any = true;
        }
        _cachedLocalBounds = any ? acc : null;
        _localBoundsDirty = false;
        bounds = acc;
        return any;
    }

    public bool TryGetWorldBounds(out Bounds3Dd bounds)
    {
        EnsureWorldTransform();
        if (!_worldBoundsDirty && _instancedMesh is null)
        {
            if (_cachedWorldBounds is { } cached) { bounds = cached; return true; }
            bounds = default;
            return false;
        }
        if (!TryGetLocalBounds(out var local))
        {
            _cachedWorldBounds = null;
            _worldBoundsDirty = false;
            bounds = default;
            return false;
        }
        var world = local.Transform(_worldMatrix);
        _cachedWorldBounds = world;
        _worldBoundsDirty = false;
        bounds = world;
        return true;
    }

    public string GetHierarchyPath()
    {
        var parts = new Stack<string>();
        for (var node = this; node is not null; node = node.Parent)
            parts.Push(node.Name);
        return string.Join("/", parts);
    }

    internal void AddChildInternal(Scene3DNode child)
    {
        _children.Add(child);
        child.Parent = this;
        child.MarkTransformDirty();
        child.MarkVisibilityDirty();
    }

    internal bool RemoveChildInternal(Scene3DNode child)
    {
        if (!_children.Remove(child)) return false;
        child.Parent = null;
        return true;
    }

    internal void MarkTransformDirty()
    {
        if (_explicitLocalMatrix is null) _localDirty = true;
        if (!_worldDirty)
        {
            MarkSubtreeWorldDirty(this);
            Owner?.TrackDirtyTransformNode(this);
        }
        Owner?.NotifyChanged(structure: false, transform: true);
    }

    private static void MarkSubtreeWorldDirty(Scene3DNode node)
    {
        node._worldDirty = true;
        node._worldBoundsDirty = true;
        var children = node._children;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            if (!child._worldDirty)
                MarkSubtreeWorldDirty(child);
        }
    }

    internal void MarkVisibilityDirty()
    {
        var stack = new Stack<Scene3DNode>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var current = stack.Pop();
            current._visibilityDirty = true;
            for (var i = 0; i < current._children.Count; i++)
                stack.Push(current._children[i]);
        }
        Owner?.NotifyChanged(structure: false, transform: false);
    }

    private void InvalidateBounds()
    {
        _localBoundsDirty = true;
        _worldBoundsDirty = true;
        Owner?.NotifyChanged(structure: false, transform: false);
    }

    internal int EnsureWorldTransform()
    {
        if (!_worldDirty) return 0;
        var updated = 0;
        if (Parent is not null && Parent._worldDirty)
            updated += Parent.EnsureWorldTransform();
        var local = LocalMatrix;
        _worldMatrix = Parent is null ? local : local * Parent._worldMatrix;
        _worldDirty = false;
        _worldBoundsDirty = true;
        return updated + 1;
    }

    internal void EnsureVisibility()
    {
        if (!_visibilityDirty) return;
        var chain = new Stack<Scene3DNode>();
        for (var cur = this; cur is not null && cur._visibilityDirty; cur = cur.Parent)
            chain.Push(cur);
        while (chain.Count > 0)
        {
            var node = chain.Pop();
            node._effectivelyVisible = node._isVisible && (node.Parent is null || node.Parent._effectivelyVisible);
            node._visibilityDirty = false;
        }
    }
}

/// <summary>Hierarchical double-precision 3D scene graph implementing IRender3DContent.
/// Supports incremental dirty-subtree transform propagation, lights, section clip planes, and configurable budgets.</summary>
public sealed class Scene3DGraph : IRender3DContent
{
    private long _nextNodeId;
    private readonly Dictionary<SceneNodeId, Scene3DNode> _nodes = new();
    private readonly List<Scene3DNode> _dirtyTransformRoots = new();
    private readonly List<Light3D> _lights = new();
    private readonly List<ClipPlane3D> _clipPlanes = new();
    private Vector3 _ambientSkyColor = new(0.85f, 0.90f, 0.98f);
    private Vector3 _ambientGroundColor = new(0.25f, 0.24f, 0.22f);
    private float _ambientIntensity = 0.35f;

    public Scene3DNode Root { get; }
    public Render3DSceneBudgets Budgets { get; }
    public long Version { get; private set; } = 1;
    public long StructureVersion { get; private set; } = 1;
    public long TransformVersion { get; private set; } = 1;
    public int NodeCount => _nodes.Count;
    public IReadOnlyList<Light3D> Lights => _lights;
    public IReadOnlyList<ClipPlane3D> ClipPlanes => _clipPlanes;

    public Vector3 AmbientSkyColor
    {
        get => _ambientSkyColor;
        set
        {
            if (!Bounds3D.Valid(value) || value.X < 0 || value.Y < 0 || value.Z < 0) throw new ArgumentOutOfRangeException(nameof(value));
            _ambientSkyColor = value;
            NotifyChanged(false, false);
        }
    }

    public Vector3 AmbientGroundColor
    {
        get => _ambientGroundColor;
        set
        {
            if (!Bounds3D.Valid(value) || value.X < 0 || value.Y < 0 || value.Z < 0) throw new ArgumentOutOfRangeException(nameof(value));
            _ambientGroundColor = value;
            NotifyChanged(false, false);
        }
    }

    public float AmbientIntensity
    {
        get => _ambientIntensity;
        set
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || value > 4) throw new ArgumentOutOfRangeException(nameof(value));
            _ambientIntensity = value;
            NotifyChanged(false, false);
        }
    }

    public event EventHandler? Changed;

    public Scene3DGraph(Render3DSceneBudgets? budgets = null, string rootName = "Root")
    {
        Budgets = budgets ?? Render3DSceneBudgets.Default;
        var rootId = NextId();
        Root = new(this, rootId, rootName);
        _nodes.Add(rootId, Root);
    }

    public Scene3DNode CreateNode(string name, Scene3DNode? parent = null)
    {
        var targetParent = parent ?? Root;
        if (!ReferenceEquals(targetParent.Owner, this))
            throw new InvalidOperationException("Parent node does not belong to this scene graph.");
        if (_nodes.Count >= Budgets.MaximumNodes)
            throw new InvalidOperationException($"Scene graph node budget exceeded ({Budgets.MaximumNodes}).");
        var id = NextId();
        var node = new Scene3DNode(this, id, name);
        _nodes.Add(id, node);
        targetParent.AddChildInternal(node);
        NotifyChanged(structure: true, transform: true);
        return node;
    }

    public void Reparent(Scene3DNode node, Scene3DNode newParent)
    {
        if (node is null) throw new ArgumentNullException(nameof(node));
        if (newParent is null) throw new ArgumentNullException(nameof(newParent));
        if (!ReferenceEquals(node.Owner, this) || !ReferenceEquals(newParent.Owner, this))
            throw new InvalidOperationException("Nodes must belong to this scene graph.");
        if (ReferenceEquals(node, Root))
            throw new InvalidOperationException("Cannot reparent the scene root.");
        if (ReferenceEquals(node.Parent, newParent)) return;
        for (var cur = newParent; cur is not null; cur = cur.Parent)
            if (ReferenceEquals(cur, node)) throw new InvalidOperationException("Reparenting would create a hierarchy cycle.");
        node.Parent?.RemoveChildInternal(node);
        newParent.AddChildInternal(node);
        NotifyChanged(structure: true, transform: true);
    }

    public bool RemoveNode(SceneNodeId id)
    {
        if (!_nodes.TryGetValue(id, out var node)) return false;
        if (ReferenceEquals(node, Root))
            throw new InvalidOperationException("Cannot remove the root node.");
        node.Parent?.RemoveChildInternal(node);
        var stack = new Stack<Scene3DNode>();
        stack.Push(node);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            _nodes.Remove(cur.Id);
            cur.Owner = null;
            for (var i = 0; i < cur.Children.Count; i++)
                stack.Push(cur.Children[i]);
        }
        NotifyChanged(structure: true, transform: true);
        return true;
    }

    public bool TryGetNode(SceneNodeId id, out Scene3DNode? node) => _nodes.TryGetValue(id, out node);

    public IReadOnlyList<Scene3DNode> FindNodesByName(string name)
    {
        if (string.IsNullOrEmpty(name)) return Array.Empty<Scene3DNode>();
        var list = new List<Scene3DNode>();
        foreach (var node in _nodes.Values)
            if (string.Equals(node.Name, name, StringComparison.Ordinal))
                list.Add(node);
        return list;
    }

    public void AddLight(Light3D light)
    {
        if (light is null) throw new ArgumentNullException(nameof(light));
        if (_lights.Count >= Render3DSceneBudgets.MaxActiveLights)
            throw new InvalidOperationException($"Maximum {Render3DSceneBudgets.MaxActiveLights} scene lights exceeded.");
        _lights.Add(light);
        NotifyChanged(false, false);
    }

    public bool RemoveLight(Light3D light)
    {
        if (!_lights.Remove(light)) return false;
        NotifyChanged(false, false);
        return true;
    }

    public void ClearLights()
    {
        if (_lights.Count == 0) return;
        _lights.Clear();
        NotifyChanged(false, false);
    }

    public void AddClipPlane(ClipPlane3D plane)
    {
        if (_clipPlanes.Count >= Render3DSceneBudgets.MaxActiveClipPlanes)
            throw new InvalidOperationException($"Maximum {Render3DSceneBudgets.MaxActiveClipPlanes} section clip planes exceeded.");
        _clipPlanes.Add(plane);
        NotifyChanged(false, false);
    }

    public void SetClipPlane(int index, ClipPlane3D plane)
    {
        if ((uint)index >= (uint)_clipPlanes.Count) throw new ArgumentOutOfRangeException(nameof(index));
        _clipPlanes[index] = plane;
        NotifyChanged(false, false);
    }

    public void ClearClipPlanes()
    {
        if (_clipPlanes.Count == 0) return;
        _clipPlanes.Clear();
        NotifyChanged(false, false);
    }

    /// <summary>Updates world transforms only for dirty subtrees. Returns the number of nodes recalculated.</summary>
    public int UpdateWorldTransforms()
    {
        if (_dirtyTransformRoots.Count == 0)
            return Root.IsWorldDirty ? UpdateSubtree(Root) : 0;

        var updated = 0;
        for (var i = 0; i < _dirtyTransformRoots.Count; i++)
        {
            var root = _dirtyTransformRoots[i];
            if (!ReferenceEquals(root.Owner, this) || !root.IsWorldDirty) continue;
            updated += UpdateSubtree(root);
        }
        _dirtyTransformRoots.Clear();
        return updated;
    }

    public bool TryGetWorldBounds(out Bounds3Dd bounds, uint layerMask = uint.MaxValue)
    {
        UpdateWorldTransforms();
        var any = false;
        Bounds3Dd acc = default;
        var stack = new Stack<Scene3DNode>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            node.EnsureVisibility();
            if (!node.IsEffectivelyVisible) continue;
            if ((node.LayerMask & layerMask) != 0 && node.TryGetWorldBounds(out var nb))
            {
                acc = any ? acc.Union(nb) : nb;
                any = true;
            }
            for (var i = 0; i < node.Children.Count; i++)
                stack.Push(node.Children[i]);
        }
        bounds = acc;
        return any;
    }

    /// <summary>Computes camera-fit world bounds, skipping any node (and its entire subtree) whose
    /// <see cref="Scene3DNode.IncludeInSceneBounds"/> is false. Returns false when all nodes are excluded.</summary>
    public bool TryGetFitBounds(out Bounds3Dd bounds, uint layerMask = uint.MaxValue)
    {
        UpdateWorldTransforms();
        var any = false;
        Bounds3Dd acc = default;
        var stack = new Stack<Scene3DNode>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            node.EnsureVisibility();
            if (!node.IsEffectivelyVisible || !node.IncludeInSceneBounds) continue;
            if ((node.LayerMask & layerMask) != 0 && node.TryGetWorldBounds(out var nb))
            {
                acc = any ? acc.Union(nb) : nb;
                any = true;
            }
            for (var i = 0; i < node.Children.Count; i++)
                stack.Push(node.Children[i]);
        }
        bounds = acc;
        return any;
    }

    public IEnumerable<Scene3DNode> EnumerateNodes() => _nodes.Values;

    /// <summary>Notifies attached 3D sessions after in-place payload mutations (e.g. InstancedMesh3D.SetInstance).</summary>
    public void MarkModified(bool transformChanged = true) => NotifyChanged(structure: false, transform: transformChanged);

    internal void TrackDirtyTransformNode(Scene3DNode node) => _dirtyTransformRoots.Add(node);

    internal void NotifyChanged(bool structure, bool transform)
    {
        Version++;
        if (structure) StructureVersion++;
        if (transform) TransformVersion++;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static int UpdateSubtree(Scene3DNode root)
    {
        var updated = root.EnsureWorldTransform();
        var children = root.Children;
        for (var i = 0; i < children.Count; i++)
        {
            if (children[i].IsWorldDirty)
                updated += UpdateSubtree(children[i]);
        }
        return updated;
    }

    private SceneNodeId NextId() => new(System.Threading.Interlocked.Increment(ref _nextNodeId));
}
