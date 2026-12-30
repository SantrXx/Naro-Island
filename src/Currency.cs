using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace Naro
{
    internal sealed class Currency
    {
        private decimal amount;
        private string from,to;
        private static readonly Dictionary<string,string> names=CurrencyNames();

        private static Dictionary<string,string> CurrencyNames()
        {
            var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures)){
                try{
                    var region=new RegionInfo(culture.Name);
                    result[region.CurrencyEnglishName]=region.ISOCurrencySymbol;
                    result[region.CurrencyNativeName]=region.ISOCurrencySymbol;
                }catch(ArgumentException){}
            }
            foreach(var line in new[]{
                "USD|$|долл|доллар|доллара|доллары|долларов|долларов сша|бакс|бакса|баксов|баксы|dollar|dollars",
                "RUB|₽|р|руб|рубли|рубль|рубля|рублей|ruble|rubles|roubles",
                "EUR|€|евро|euro|euros","CNY|юань|юаня|юаней|юани|yuan|rmb|юанях",
                "JPY|¥|иена|иены|иен|иену|йена|йену|йены|йен|yen",
                "GBP|£|фунты|фунт|фунта|фунтов|фунт стерлингов|фунты стерлингов|фунтов стерлингов|pounds|pound",
                "TRY|₺|лира|лиру|лиры|лир|турецких лир|турецкие лиры|lira",
                "KZT|₸|тенге|тг|tenge","UAH|₴|грн|гривна|гривну|гривны|гривен|hryvnia",
                "BYN|бел руб|белорусский рубль|белорусские рубли|белорусских рублей|бел рубли|белруб",
                "AMD|֏|драм|драма|драмов|драмы","GEL|₾|лари","AZN|₼|манат|манаты|маната|манатов",
                "KGS|сом|сома|сомов|сомы","UZS|сум|сумов|сума|сумы","TJS|сомони","MNT|тугрик|тугрики|тугриков",
                "AED|дирхам|дирхама|дирхамы|дирхамов|дирхамы оаэ|dirhams","THB|฿|бат|бата|батов|баты|baht",
                "INR|₹|рупия|рупию|рупии|рупий|rupees","IDR|индонезийские рупии|индонезийских рупий",
                "VND|₫|донг|донгов|донги","KRW|₩|вона|вон|воны|won","ILS|₪|шекель|шекеля|шекелей|шекели",
                "CHF|франк|франки|франков|швейцарские франки|francs","PLN|злотый|злотые|злотых|злотого|zł",
                "CZK|чешские кроны|чешских крон|kč","SEK|шведские кроны|шведских крон","NOK|норвежские кроны|норвежских крон",
                "HUF|форинт|форинтов|форинты","RSD|динар|динаров|динары","MDL|молдавские леи|молдавских леев",
                "CAD|канадских долларов|канадские доллары|c$","AUD|австралийских долларов|австралийские доллары|a$",
                "HKD|гонконгские доллары|гонконгских долларов|hk$","MXN|мексиканских песо|мексиканские песо",
                "BRL|реал|реалов|реалы|r$","EGP|египетские фунты|египетских фунтов","ZAR|рэнд|рэнды|рэндов",
                "BTC|₿|биткоин|биткоина|биткоинов|биткоины|bitcoin","ETH|эфир|эфира|эфиров|ethereum"
            }){
                var parts=line.Split('|');
                foreach(var name in parts)result[name]=parts[0];
            }
            return result;
        }

        private static string Code(string value)
        {
            value=Regex.Replace(value.TrimEnd('.'),@"\s+"," ");
            string code;
            if(names.TryGetValue(value,out code))return code;
            return Regex.IsMatch(value,@"^[a-zA-Z]{3,8}$")?value.ToUpperInvariant():null;
        }
        internal static Currency Parse(string text)
        {
            if(text.Length>250)return null;
            var m=Regex.Match(text.Trim(),@"^([+-]?\d{1,15}(?:[.,]\d{1,8})?)\s*(.+?)\s+(?:в|to|in|→|->|=)\s+(.+)$",RegexOptions.IgnoreCase);
            if(!m.Success)return null;
            var query=new Currency{from=Code(m.Groups[2].Value),to=Code(m.Groups[3].Value)};
            if(query.from==null || query.to==null || !decimal.TryParse(m.Groups[1].Value.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out query.amount))return null;
            return query;
        }
        internal sealed class Rates
        {
            internal DateTime Date,Loaded;
            internal bool World;
            public sealed class WorldTable
            {
                public string date{get;set;}
                public Dictionary<string,decimal> usd{get;set;}
            }
            internal static Rates ReadWorld(byte[] bytes)
            {
                var table=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<WorldTable>(System.Text.Encoding.UTF8.GetString(bytes));
                var rates=new Rates{World=true,Loaded=DateTime.UtcNow,Date=DateTime.ParseExact(table.date,"yyyy-MM-dd",CultureInfo.InvariantCulture)};
                rates.Values.Clear();
                foreach(var row in table.usd){
                    if(row.Value>0 && row.Value<=1000000000000000000m && Regex.IsMatch(row.Key,"^[a-zA-Z]{3,8}$"))
                        rates.Values[row.Key.ToUpperInvariant()]=1m/row.Value;
                }
                if(rates.Values["USD"]!=1 || !rates.Values.ContainsKey("EUR"))throw new InvalidDataException();
                return rates;
            }
            internal readonly Dictionary<string,decimal> Values=new Dictionary<string,decimal>{{"RUB",1}};
            internal static Rates Read(byte[] data)
            {
                var xml=new XmlDocument{XmlResolver=null};
                using(var stream=new MemoryStream(data))
                using(var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=512000}))
                    xml.Load(reader);
                var rates=new Rates{Loaded=DateTime.UtcNow,Date=DateTime.ParseExact(xml.DocumentElement.GetAttribute("Date"),"dd.MM.yyyy",CultureInfo.InvariantCulture)};
                foreach(XmlNode node in xml.SelectNodes("/ValCurs/Valute")){
                    string code=node["CharCode"].InnerText;
                    int nominal=int.Parse(node["Nominal"].InnerText,CultureInfo.InvariantCulture);
                    decimal value=decimal.Parse(node["Value"].InnerText.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture);
                    if(value<=0 || nominal<=0)throw new InvalidDataException();
                    rates.Values.Add(code,value/nominal);
                }
                if(!rates.Values.ContainsKey("USD"))throw new InvalidDataException();
                return rates;
            }
        }
        private static volatile Rates domestic,world;
        internal async Task<Rates> Fetch(CancellationToken token)
        {
            Rates main=null;
            try{main=await Download(false,token).ConfigureAwait(false);}
            catch(Exception){token.ThrowIfCancellationRequested();}
            if(main!=null && main.Values.ContainsKey(from) && main.Values.ContainsKey(to))return main;
            return await Download(true,token).ConfigureAwait(false);
        }

        private static async Task<Rates> Download(bool global,CancellationToken token)
        {
            var prior=global?world:domestic;
            if(prior!=null && DateTime.UtcNow-prior.Loaded<TimeSpan.FromHours(1))return prior;
            try{
                using(var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false})){
                    http.Timeout=TimeSpan.FromSeconds(8);
                    http.MaxResponseContentBufferSize=512000;
                    using(var reply=await http.GetAsync(global?"https://cdn.jsdelivr.net/npm/@fawazahmed0/currency-api@latest/v1/currencies/usd.json":"https://www.cbr.ru/scripts/XML_daily.asp",token).ConfigureAwait(false)){
                        reply.EnsureSuccessStatusCode();
                        var bytes=await reply.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        var rates=global?Rates.ReadWorld(bytes):Rates.Read(bytes);
                        token.ThrowIfCancellationRequested();
                        if(global)world=rates;else domestic=rates;
                        return rates;
                    }
                }
            }catch(Exception){
                token.ThrowIfCancellationRequested();
                if(prior==null)throw;
                return prior;
            }
        }
        internal string Convert(Rates rates)
        {
            decimal a,b;
            if(!rates.Values.TryGetValue(from,out a) || !rates.Values.TryGetValue(to,out b))return null;
            decimal value;
            try{value=decimal.Round(amount*a/b,12);}
            catch(OverflowException){return null;}
            var format=(NumberFormatInfo)L.Culture.NumberFormat.Clone();
            format.NumberGroupSeparator=" ";
            return value.ToString(value!=0 && Math.Abs(value)<.005m?"0.############":"#,0.00",format)+" "+to;
        }
    }
}
