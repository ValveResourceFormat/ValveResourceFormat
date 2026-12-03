using ValveKeyValue;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.Animation;

partial class GraphDefinition
{
    partial void OnLoaded(KVObject data)
    {
        if (!data.ContainsKey("m_internalGraphSlots") && data.ContainsKey("m_referencedGraphSlots"))
        {
            var slotData = data.GetArray("m_referencedGraphSlots");
            var slots = new InternalGraphSlot[slotData.Count];

            for (var i = 0; i < slots.Length; i++)
            {
                slots[i] = new InternalGraphSlot(slotData[i]);
            }

            InternalGraphSlots = slots;
        }

        if (!data.ContainsKey("m_persistentNodeIndices"))
        {
            // Control parameter nodes come first, followed by the virtual parameter nodes
            var persistentNodeIndices = new List<short>();

            for (short i = 0; i < ControlParameterIDs.Length; i++)
            {
                persistentNodeIndices.Add(i);
            }

            persistentNodeIndices.AddRange(VirtualParameterNodeIndices);
            PersistentNodeIndices = [.. persistentNodeIndices];
        }
    }

    /// <summary>Finds the resource slot of the child graph that a referenced graph node plays, or -1 if it has none.</summary>
    public short GetInternalGraphDataSlotIdx(int nodeIdx)
    {
        foreach (var slot in InternalGraphSlots)
        {
            if (slot.NodeIdx == nodeIdx)
            {
                return slot.DataSlotIdx;
            }
        }

        return -1;
    }
}
