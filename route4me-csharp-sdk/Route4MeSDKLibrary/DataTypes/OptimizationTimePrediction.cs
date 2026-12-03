using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Route4MeSDK.DataTypes
{
    /// <summary>The action duration predictions returned for an optimization request.</summary>
    [DataContract]
    public sealed class OptimizationTimePrediction
    {
        [DataMember(Name = "time-prediction")]
        public List<TimePredictionModel> TimePrediction { get; set; }
    }

    /// <summary>A duration prediction for one optimization action.</summary>
    [DataContract]
    public sealed class TimePredictionModel
    {
        /// <summary>The action name, such as matrix, optimization or direction.</summary>
        [DataMember(Name = "model", EmitDefaultValue = false)]
        public string Model { get; set; }

        /// <summary>The predicted duration in the returned unit, when available.</summary>
        [DataMember(Name = "value", EmitDefaultValue = false)]
        public long? Value { get; set; }

        /// <summary>The duration unit reported by the API, such as seconds or minutes.</summary>
        [DataMember(Name = "unit", EmitDefaultValue = false)]
        public string Unit { get; set; }
    }
}
