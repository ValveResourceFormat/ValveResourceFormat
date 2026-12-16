using System.IO;
using System.Numerics.Tensors;
using ValveKeyValue;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.ResourceTypes
{
    /// <summary>
    /// Represents a post-processing resource.
    /// </summary>
    /// <seealso href="https://s2v.app/SchemaExplorer/cs2/materialsystem2/PostProcessingResource_t">PostProcessingResource_t</seealso>
    public class PostProcessing : KeyValuesOrNTRO
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PostProcessing"/> class.
        /// </summary>
        public PostProcessing() : base(BlockType.DATA, "PostProcessingResource_t")
        { }

        /// <summary>
        /// Gets the tonemap parameters.
        /// </summary>
        public KVObject? GetTonemapParams()
        {
            if (Data.GetBooleanProperty("m_bHasTonemapParams"))
            {
                return Data.GetSubCollection("m_toneMapParams");
            }

            return null;
        }

        /// <summary>
        /// Gets the bloom parameters.
        /// </summary>
        public KVObject? GetBloomParams()
        {
            if (Data.GetBooleanProperty("m_bHasBloomParams"))
            {
                return Data.GetSubCollection("m_bloomParams");
            }

            return null;
        }

        /// <summary>
        /// Gets the vignette parameters.
        /// </summary>
        public KVObject? GetVignetteParams()
        {
            if (Data.GetBooleanProperty("m_bHasVignetteParams"))
            {
                return Data.GetSubCollection("m_vignetteParams");
            }

            return null;
        }

        /// <summary>
        /// Gets the local contrast parameters.
        /// </summary>
        public KVObject? GetLocalContrastParams()
        {
            if (Data.GetBooleanProperty("m_bHasLocalContrastParams"))
            {
                return Data.GetSubCollection("m_localConstrastParams");
            }

            return null;
        }

        /// <summary>
        /// Determines whether color correction is enabled.
        /// </summary>
        public bool HasColorCorrection()
        {
            if (Data.TryGetValue("m_bHasColorCorrection", out var value))
            {
                return (bool)value;
            }

            return true; // Assumed true pre Aperture Desk Job
        }

        /// <summary>
        /// Gets the color correction LUT dimension.
        /// </summary>
        public int GetColorCorrectionLUTDimension()
            => Data.GetInt32Property("m_nColorCorrectionVolumeDim");

        /// <summary>
        /// Gets the color correction LUT data.
        /// </summary>
        public byte[] GetColorCorrectionLUT()
        {
            var dimension = (long)GetColorCorrectionLUTDimension();
            var lut = Data.GetArray<byte>("m_colorCorrectionVolumeData");

            // A resource without color correction has no data and a dimension of zero
            if (dimension < 0 || lut.Length != dimension * dimension * dimension * 4)
            {
                throw new InvalidDataException($"Color correction volume data of {lut.Length} bytes does not match dimension {dimension}.");
            }

            return lut;
        }

        /// <summary>
        /// Gets the color correction LUT data converted to RAW format (alpha bytes stripped).
        /// </summary>
        public byte[] GetRAWData()
        {
            var lut = GetColorCorrectionLUT();
            var raw = new byte[lut.Length - lut.Length / 4];

            var j = 0;
            for (var i = 0; i < lut.Length; i++)
            {
                // Skip each 4th byte, for RAW format
                if (((i + 1) % 4) == 0)
                {
                    continue;
                }

                raw[j++] = lut[i];
            }

            return raw;
        }

        /// <summary>
        /// Converts this post-processing resource to Valve post-processing format.
        /// </summary>
        public string ToValvePostProcessing(bool preloadLookupTable = false, string lutFileName = "")
            => BuildValvePostProcessing(preloadLookupTable, lutFileName).ToKV3String();

        /// <summary>
        /// Converts this post-processing resource to Valve post-processing format, encoded as UTF-8.
        /// </summary>
        internal byte[] ToValvePostProcessingBytes(bool preloadLookupTable, string lutFileName)
            => BuildValvePostProcessing(preloadLookupTable, lutFileName).ToKV3Bytes();

        private KVObject BuildValvePostProcessing(bool preloadLookupTable, string lutFileName)
        {
            var outKV3 = new KVObject
            {
                { "_class", "CPostProcessData" }
            };

            var layers = KVObject.Array();

            var tonemapParams = GetTonemapParams();
            var bloomParams = GetBloomParams();
            var vignetteParams = GetVignetteParams();
            var localContrastParams = GetLocalContrastParams();

            if (tonemapParams != null)
            {
                var tonemappingLayer = new KVObject();
                {
                    tonemappingLayer.Add("_class", "CToneMappingLayer");
                    tonemappingLayer.Add("m_name", "Tone Mapping");
                    tonemappingLayer.Add("m_nOpacityPercent", 100);
                    tonemappingLayer.Add("m_bVisible", true);
                    tonemappingLayer.Add("m_pLayerMask", KVObject.Null());

                    tonemappingLayer.Add("m_params", KVObject.Collection(tonemapParams.Children));
                }

                layers.Add(tonemappingLayer);
            }

            if (bloomParams != null)
            {
                var bloomLayer = new KVObject();
                {
                    bloomLayer.Add("_class", "CBloomLayer");
                    bloomLayer.Add("m_name", "Bloom");
                    bloomLayer.Add("m_nOpacityPercent", 100);
                    bloomLayer.Add("m_bVisible", true);
                    bloomLayer.Add("m_pLayerMask", KVObject.Null());

                    bloomLayer.Add("m_params", KVObject.Collection(bloomParams.Children));
                }

                layers.Add(bloomLayer);
            }

            if (vignetteParams != null)
            {
                // TODO: How does the vignette layer look like?
            }

            if (localContrastParams != null)
            {
                // TODO: How does the local contrast layer look like?
            }

            // All other layers are compiled into a 3D lookup table
            if (HasColorCorrection())
            {
                var ccLayer = new KVObject();
                {
                    ccLayer.Add("_class", "CColorLookupColorCorrectionLayer");
                    ccLayer.Add("m_name", "VRF Extracted Lookup Table");
                    ccLayer.Add("m_nOpacityPercent", 100);
                    ccLayer.Add("m_bVisible", true);
                    ccLayer.Add("m_pLayerMask", KVObject.Null());
                    ccLayer.Add("m_fileName", lutFileName);

                    KVObject lut;

                    if (preloadLookupTable)
                    {
                        var raw = GetRAWData();
                        var values = new double[raw.Length];

                        TensorPrimitives.ConvertTruncating<byte, double>(raw, values);
                        TensorPrimitives.Divide(values, 255d, values);

                        lut = KVObject.PackedArray(values);
                    }
                    else
                    {
                        lut = KVObject.Array();
                    }

                    ccLayer.Add("m_lut", lut);
                    ccLayer.Add("m_nDim", GetColorCorrectionLUTDimension());
                }

                layers.Add(ccLayer);
            }

            outKV3.Add("m_layers", layers);

            return outKV3;
        }
    }
}
