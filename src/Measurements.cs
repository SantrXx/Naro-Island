using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using UnitsNet;
using UnitsNet.Units;

namespace Naro
{
    internal static class Measurements
    {
        private static readonly Dictionary<string,List<Enum>> units=new Dictionary<string,List<Enum>>(StringComparer.OrdinalIgnoreCase);
        private static void Add(Enum unit,string aliases)
        {
            foreach(var alias in aliases.Split(' ')){
                List<Enum> options;
                if(!units.TryGetValue(alias,out options))units[alias]=options=new List<Enum>();
                options.Add(unit);
            }
        }
        static Measurements()
        {
            Add(LengthUnit.Millimeter,"mm мм");Add(LengthUnit.Centimeter,"cm см");Add(LengthUnit.Meter,"m м метр метра метров meter meters");
            Add(LengthUnit.Kilometer,"km км километр километра километров");Add(LengthUnit.Mile,"mi миля мили миль mile miles");
            Add(LengthUnit.Inch,"in inch inches дюйм дюйма дюймов");Add(LengthUnit.Foot,"ft foot feet фут футов");
            Add(AreaUnit.SquareMeter,"м² m² м2 m2");Add(AreaUnit.SquareKilometer,"км² km² км2 km2");
            Add(AreaUnit.Hectare,"ha га гектар гектаров");Add(AreaUnit.SquareCentimeter,"cm² см² cm2 см2");Add(AreaUnit.Acre,"acre акр");
            Add(VolumeUnit.Liter,"л l liter litre литр литра литров");Add(VolumeUnit.Milliliter,"мл ml");Add(VolumeUnit.CubicMeter,"м³ m³ м3 m3");
            Add(VolumeUnit.UsGallon,"gal usgal гал");Add(VolumeUnit.ImperialGallon,"gal ukgal гал");
            Add(MassUnit.Kilogram,"кг kg килограмм килограммов");Add(MassUnit.Gram,"г g грамм граммов");Add(MassUnit.Milligram,"мг mg");
            Add(MassUnit.Tonne,"т t tonne");Add(MassUnit.Pound,"lb lbs фунт фунтов");Add(MassUnit.Ounce,"oz унция");
            Add(TemperatureUnit.DegreeCelsius,"°c °с c с");Add(TemperatureUnit.DegreeFahrenheit,"°f f");Add(TemperatureUnit.Kelvin,"k к");
            Add(SpeedUnit.KilometerPerHour,"км/ч кмч km/h kmh kph");Add(SpeedUnit.MeterPerSecond,"м/с мс m/s");Add(SpeedUnit.MilePerHour,"mph миль/ч");
            Add(PressureUnit.Pascal,"pa па");Add(PressureUnit.Kilopascal,"kpa кпа");Add(PressureUnit.Bar,"bar бар");Add(PressureUnit.Atmosphere,"atm атм");
            Add(PressureUnit.MillimeterOfMercury,"mmhg ммртст");Add(PressureUnit.PoundForcePerSquareInch,"psi");
            Add(PowerUnit.Watt,"w вт");Add(PowerUnit.Kilowatt,"kw квт");Add(PowerUnit.MetricHorsepower,"л.с. лс");Add(PowerUnit.MechanicalHorsepower,"hp");
            Add(EnergyUnit.Joule,"j дж");Add(EnergyUnit.Kilojoule,"kj кдж");Add(EnergyUnit.WattHour,"wh втч вт·ч");Add(EnergyUnit.KilowattHour,"kwh квтч квт·ч");Add(EnergyUnit.Kilocalorie,"kcal ккал");
        }

        internal static string[] ConvertText(string query)
        {
            if(query.Length>250)return new string[0];
            var match=Regex.Match(query.Trim(),@"^([+-]?\d+(?:[.,]\d+)?)\s*([^\s]+)\s+(?:в|to|in|→|->|=)\s+([^\s]+)$",RegexOptions.IgnoreCase);
            double number;
            List<Enum> from,to;
            string target=match.Groups[3].Value;
            if(!match.Success || !units.TryGetValue(match.Groups[2].Value,out from) || !units.TryGetValue(target,out to) ||
                !double.TryParse(match.Groups[1].Value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out number))return new string[0];
            if(target.Equals("кмч",StringComparison.OrdinalIgnoreCase))target="км/ч";
            if(target.Equals("мс",StringComparison.OrdinalIgnoreCase))target="м/с";
            var results=new List<string>();
            var format=(NumberFormatInfo)L.Culture.NumberFormat.Clone();
            format.NumberGroupSeparator=" ";
            foreach(var a in from)foreach(var b in to)
                if(a.GetType()==b.GetType()){
                    var value=UnitConverter.Convert(number,a,b);
                    string suffix=(from.Count>1 || to.Count>1)?(a.Equals(VolumeUnit.UsGallon)||b.Equals(VolumeUnit.UsGallon)?" (US)":" (UK)"):"";
                    results.Add(value.ToString(Math.Abs(value)>0 && Math.Abs(value)<.005?"0.##########":"#,0.##",format)+" "+target+suffix);
                }
            return results.Distinct().ToArray();
        }
    }
}
