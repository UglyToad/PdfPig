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

        /// <summary>The original dictionary, containing only the node's own entries.</summary>
        public DictionaryToken Dictionary { get; }

        /// <summary>The final indirect object containing the node, or null for a direct dictionary.</summary>
        public IndirectReference? Reference { get; }

        /// <summary>Whether any child passes the rules, including an edge to a previously visited node.</summary>
        public bool HasChildren { get; private set; }

        internal PdfTreeNode(Structure structure, PdfTreeRules rules, IToken token, PdfTreeNode? parent)
        {
            this.structure = structure;
            this.rules = rules;
            this.parent = parent;
            Dictionary = DirectObjectFinder.Resolve(token, structure.TokenScanner, out var reference) as DictionaryToken
                ?? throw new PdfDocumentFormatException("Expected a dictionary as a tree node.");
            Reference = reference;
        }

        /// <summary>
        /// Looks up an entry, resolving indirect references and retaining the node on which it was defined.
        /// Only keys configured as inheritable are read from ancestors. A PDF null entry is treated as absent.
        /// </summary>
        public bool TryGetValue(NameToken key, out PdfTreeValue value)
        {
            if (key is null)
            {
                throw new ArgumentNullException(nameof(key));
            }

            var inherit = rules.IsInheritable(key);
            for (PdfTreeNode? node = this; node != null; node = inherit ? node.parent : null)
            {
                if (node.Dictionary.TryGet(key, out var raw))
                {
                    var resolved = DirectObjectFinder.Resolve(raw, structure.TokenScanner, out var reference);
                    if (resolved is not NullToken)
                    {
                        value = new PdfTreeValue(resolved, node, reference);
                        return true;
                    }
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
            var root = this;
            for (var node = this; node != null; node = node.parent)
            {
                root = node;
                if (node.Reference is { } reference)
                {
                    visited.Add(reference);
                }
            }

            var pending = new Queue<PdfTreeNode>();
            pending.Enqueue(this);
            while (pending.Count > 0)
            {
                var node = pending.Dequeue();
                var any = false;
                foreach (var child in node.GetChildren())
                {
                    any = true;
                    if (child.Reference is { } reference && (!visited.Add(reference) ||
                        (root.Reference is null && ReferenceEquals(child.Dictionary, root.Dictionary))))
                    {
                        continue;
                    }

                    pending.Enqueue(child);
                }

                node.HasChildren = any;
                yield return node;
            }
        }

        private IEnumerable<PdfTreeNode> GetChildren()
        {
            var key = rules.GetChildrenKey(Dictionary);
            if (key is null || !Dictionary.TryGet(key, out var raw))
            {
                yield break;
            }

            var resolved = DirectObjectFinder.Resolve(raw, structure.TokenScanner, out _);
            if (resolved is NullToken)
            {
                yield break;
            }
            if (resolved is not ArrayToken children)
            {
                throw new PdfDocumentFormatException($"Expected an array at {key} in the tree node.");
            }

            foreach (var entry in children.Data)
            {
                var child = new PdfTreeNode(structure, rules, entry, this);
                if (rules.IsChild is null || rules.IsChild(structure, Dictionary, child.Dictionary, child.Reference))
                {
                    yield return child;
                }
            }
        }
    }
}
