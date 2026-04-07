using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class DiagramDtos { 
    [Serializable]
    public class Node
    {
        public string name;
        public string description;
        public string id;
        public int community;
        public int inner_community;
        public int degree;
    }

    [Serializable]
    public class Link
    {
        public string source;
        public string target;
        public float length;
        public int weight;
    }

    [Serializable]
    public class ForceDiagramSource
    {
        public List<Node> nodes = new();
        public List<Link> links = new();

        public ForceDiagramSource CreateCopy()
        {
            var newNodes = new Node[nodes.Count];
            var newLinks = new Link[links.Count];

            nodes.CopyTo(newNodes);
            links.CopyTo(newLinks);

            return new ForceDiagramSource
            {
                nodes = newNodes.ToList(),
                links = newLinks.ToList(),
            };
        }
    }
}