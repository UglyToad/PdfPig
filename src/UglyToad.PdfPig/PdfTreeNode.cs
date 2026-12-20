namespace UglyToad.PdfPig
{
    using System;
    using System.Collections.Generic;
    using Core;
    using Parser.Parts;
    using Tokens;

    /// <summary>A dictionary visited by a tree traversal and its inheritance context.</summary>
    public sealed class PdfTreeNode
    {
        private readonly Structure structure;
        private readonly PdfTreeRules rules;
        private readonly PdfTreeNode? parent;
        private readonly (IndirectReference Array, int Index)? inlinePosition;
        private Dictionary<NameToken, PdfTreeValue?>? inheritedValues;

        /// <summary>The original dictionary, containing only the node's own entries.</summary>
        public DictionaryToken Dictionary { get; }

        /// <summary>The final indirect object containing the node, or null for a direct dictionary.</summary>
        public IndirectReference? Reference { get; }

        /// <summary>Whether any child passes the rules, including an edge to a previously visited node.</summary>
        public bool HasChildren { get; private set; }

        internal PdfTreeNode(Structure structure, PdfTreeRules rules, DictionaryToken dictionary, IndirectReference? reference)
        {
            this.structure = structure;
            this.rules = rules;
            Dictionary = dictionary;
            Reference = reference;
        }

        private PdfTreeNode(PdfTreeNode parent, DictionaryToken dictionary, IndirectReference? reference,
            (IndirectReference Array, int Index)? inlinePosition)
        {
            structure = parent.structure;
            rules = parent.rules;
            this.parent = parent;
            this.inlinePosition = inlinePosition;
            Dictionary = dictionary;
            Reference = reference;
        }

        /// <summary>
        /// Looks up an entry, resolving indirect references and retaining the node on which it was defined.
        /// Only keys configured as inheritable are read from ancestors. PDF null and undefined references are treated as absent.
        /// </summary>
        public bool TryGetValue(NameToken key, out PdfTreeValue value)
        {
            if (key is null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            if (!rules.IsInheritable(key))
            {
                return TryGetLocalValue(key, out value);
            }

            PdfTreeValue? inherited = null;
            PdfTreeNode? node = this;
            for (; node is not null; node = node.parent)
            {
                if (node.inheritedValues?.TryGetValue(key, out inherited) == true)
                {
                    break;
                }

                if (node.TryGetLocalValue(key, out var local))
                {
                    inherited = local;
                    (node.inheritedValues ??= [])[key] = inherited;
                    break;
                }
            }

            // Cache the result along the traversed path, including missing values, without recursion.
            for (var descendant = this; descendant != node; descendant = descendant.parent!)
            {
                (descendant.inheritedValues ??= [])[key] = inherited;
            }

            value = inherited.GetValueOrDefault();
            return inherited.HasValue;
        }

        private bool TryGetLocalValue(NameToken key, out PdfTreeValue value)
        {
            if (Dictionary.TryGet(key, out var raw))
            {
                var resolved = DirectObjectFinder.Resolve(raw, structure.TokenScanner, out var reference);
                if (resolved is not NullToken)
                {
                    value = new PdfTreeValue(resolved, this, reference);
                    return true;
                }
            }

            value = default;
            return false;
        }

        /// <summary>
        /// Enumerates this subtree in breadth-first order, retaining the rules and inherited values
        /// of this node. Ancestors are excluded if a child points back to them.
        /// </summary>
        public IEnumerable<PdfTreeNode> EnumerateSubtree()
        {
            var visited = new HashSet<IndirectReference>();
            var visitedInline = new HashSet<(IndirectReference Array, int Index)>();
            var root = this;
            for (var node = this; node != null; node = node.parent)
            {
                root = node;
                if (node.Reference is { } reference)
                {
                    visited.Add(reference);
                }
                if (node.inlinePosition is { } position)
                {
                    visitedInline.Add(position);
                }
            }

            var pending = new Queue<PdfTreeNode>();
            var deferred = new Queue<PdfTreeNode>();
            var expandedArrays = new Dictionary<(IndirectReference Reference, NameToken Key), bool>();
            var deferredReferences = new HashSet<IndirectReference>();
            pending.Enqueue(this);
            while (pending.Count > 0 || deferred.Count > 0)
            {
                if (pending.Count == 0)
                {
                    EnqueueUnvisited(deferred.Dequeue());
                    continue;
                }

                var node = pending.Dequeue();
                var key = rules.GetChildrenKey(node.Dictionary);
                var children = node.GetChildArray(key, out var arrayReference);
                if (children is null)
                {
                    node.HasChildren = false;
                    yield return node;
                    continue;
                }

                // The built-in AcroForm filter depends on the parent only through the selected child key.
                // A custom filter can inspect other parent entries, so its results must not be shared.
                var deferParentedFields = rules.DeferParentedFields && NameToken.Fields.Equals(key);
                var cacheArray = arrayReference.HasValue && (ReferenceEquals(rules, PdfTreeRules.AcroForm) ||
                    (!deferParentedFields && rules.IsChild is null));
                var cacheKey = (arrayReference.GetValueOrDefault(), key!);
                if (cacheArray && expandedArrays.TryGetValue(cacheKey, out var hasChildren))
                {
                    node.HasChildren = hasChildren;
                    yield return node;
                    continue;
                }

                var any = false;
                foreach (var child in node.GetChildren(children, arrayReference))
                {
                    any = true;
                    if (deferParentedFields && child.Dictionary.ContainsKey(NameToken.Parent))
                    {
                        // Keep the first deferred path, but let a normal visit through /Kids take precedence.
                        if (child.Reference is not { } reference ||
                            (!visited.Contains(reference) && deferredReferences.Add(reference)))
                        {
                            deferred.Enqueue(child);
                        }
                    }
                    else
                    {
                        EnqueueUnvisited(child);
                    }
                }

                if (cacheArray)
                {
                    expandedArrays.Add(cacheKey, any);
                }

                node.HasChildren = any;
                yield return node;
            }

            void EnqueueUnvisited(PdfTreeNode child)
            {
                if (child.Reference is { } reference)
                {
                    if (!visited.Add(reference) || (root.Reference is null && ReferenceEquals(child.Dictionary, root.Dictionary)))
                    {
                        return;
                    }
                }
                else if (child.inlinePosition is { } position && !visitedInline.Add(position))
                {
                    return;
                }

                pending.Enqueue(child);
            }
        }

        private ArrayToken? GetChildArray(NameToken? key, out IndirectReference? arrayReference)
        {
            if (key is null || !Dictionary.TryGet(key, out var raw))
            {
                arrayReference = null;
                return null;
            }

            var resolved = DirectObjectFinder.Resolve(raw, structure.TokenScanner, out arrayReference);
            if (resolved is NullToken)
            {
                return null;
            }

            return resolved as ArrayToken ?? throw new PdfDocumentFormatException($"Expected an array at {key} in the tree node.");
        }

        private IEnumerable<PdfTreeNode> GetChildren(ArrayToken children, IndirectReference? arrayReference)
        {
            for (var i = 0; i < children.Data.Count; i++)
            {
                var entry = DirectObjectFinder.Resolve(children.Data[i], structure.TokenScanner, out var reference);
                if (entry is NullToken)
                {
                    continue;
                }
                if (entry is not DictionaryToken dictionary)
                {
                    throw new PdfDocumentFormatException("Expected a dictionary as a tree node.");
                }
                if (rules.IsChild is null || rules.IsChild(structure, Dictionary, dictionary, reference))
                {
                    (IndirectReference Array, int Index)? position = reference is null && arrayReference is { } array
                        ? (array, i) : null;
                    yield return new PdfTreeNode(this, dictionary, reference, position);
                }
            }
        }
    }
}
