using System.Collections.Generic;
using UnityEngine;

public static class OutlineMeshHelper
{
    private static readonly Dictionary<Mesh, Mesh> CachedMeshes = new();

    public static Mesh GetOutlineReadyMesh(Mesh original)
    {
        if (original == null || original.subMeshCount <= 1)
            return original;

        if (CachedMeshes.TryGetValue(original, out Mesh cached) && cached != null)
            return cached;

        if (!original.isReadable)
        {
            Debug.LogWarning($"Включите Read/Write в Import Settings у модели '{original.name}'!", original);
            return original;
        }

        Mesh copy = Object.Instantiate(original);
        copy.name = original.name + "_OutlineMerged";


        int outlineSubmeshIndex = copy.subMeshCount;
        copy.subMeshCount = outlineSubmeshIndex + 1;
        copy.SetTriangles(copy.triangles, outlineSubmeshIndex);

        CachedMeshes[original] = copy;
        return copy;
    }
}