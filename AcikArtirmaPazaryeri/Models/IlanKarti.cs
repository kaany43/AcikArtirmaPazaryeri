using System.Globalization;

namespace AcikArtirmaPazaryeri.Models
{
    // İlan kartı (_IlanKart.cshtml) ve ana sayfadaki lot fişi ile sıradakiler için: ilan + teklif sayısı.
    public record IlanKarti(Muzayede Ilan, int TeklifSayisi)
    {
        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

        public string Lot => Ilan.MuzayedeId.ToString("D4");

        public MuzayedeResmi? Kapak => Ilan.MuzayedeResimleri
            .OrderByDescending(r => r.KapakMi).ThenBy(r => r.Sira).FirstOrDefault();

        // Araçta "86.000 km, benzin, otomatik", diğer ürünlerde "Saat, ikinci el"
        public string AltSatir
        {
            get
            {
                var arac = Ilan.AracDetaylari;
                if (arac != null)
                {
                    // LPG ve CNG kısaltma olduğu için küçültülmez
                    var yakit = arac.YakitTuru.GorunenAd();
                    if (arac.YakitTuru is not (YakitTuru.LPG or YakitTuru.CNG))
                    {
                        yakit = yakit.ToLower(Tr);
                    }
                    return $"{arac.Km.ToString("N0", Tr)} km, {yakit}, {arac.VitesTuru.GorunenAd().ToLower(Tr)}";
                }
                return $"{Ilan.Kategori.KategoriAdi}, {Ilan.UrunDurumu.GorunenAd().ToLower(Tr)}";
            }
        }

        // "Bagaj değişen, arka tampon boyalı"; hepsi orijinalse "Boyasız, değişensiz"; kalem yoksa null.
        // Aynı durumda 3'ten çok parça varsa tek tek yazılmaz: "5 parça boyalı".
        public string? EkspertizOzeti
        {
            get
            {
                var kalemler = Ilan.AracDetaylari?.EkspertizKalemleri;
                if (kalemler == null || kalemler.Count == 0)
                {
                    return null;
                }
                var gruplar = kalemler
                    .Where(k => k.Durum != ParcaDurumu.Orijinal)
                    .GroupBy(k => k.Durum)
                    .OrderByDescending(g => g.Key)   // önce değişen, sonra boyalı, lokal boyalı
                    .Select(g => (g.Count() > 3
                        ? $"{g.Count()} parça"
                        : string.Join(" ve ", g.OrderBy(k => k.EkspertizKalemiId).Select(k => k.Parca.ToLower(Tr))))
                        + " " + g.Key.GorunenAd().ToLower(Tr))
                    .ToList();
                if (gruplar.Count == 0)
                {
                    return "Boyasız, değişensiz";
                }
                var ozet = string.Join(", ", gruplar);
                return char.ToUpper(ozet[0], Tr) + ozet[1..];
            }
        }
    }
}
