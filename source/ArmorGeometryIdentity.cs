namespace ERRFO;

// Authored names are labels, not proof that two meshes contain the same data.
// Called only on cold mesh creation; Piece.Mesh retains the completed result.
internal static class ArmorGeometryIdentity
{
    internal static string Key(string authored,float[][] vertices,int[][] triangles)
    {
        using var lease=ArmorHashLease.Rent();
        using var writer=new ArmorHashWriter(lease.Hash);
        writer.Add(vertices.Length);writer.Add(triangles.Length);
        foreach(var row in vertices)
        {
            writer.Add(row.Length);
            foreach(float value in row)writer.Add(BitConverter.SingleToInt32Bits(value));
        }
        foreach(var row in triangles)
        {
            writer.Add(row.Length);
            foreach(int value in row)writer.Add(value);
        }
        writer.Flush();
        return authored+"|"+Convert.ToHexString(lease.Hash.GetHashAndReset());
    }
}
