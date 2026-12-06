namespace AcikArtirmaPazaryeri.Models
{
    // Liste sayfası ve ana sayfadaki ilan kartı (_IlanKart.cshtml) için: ilan + teklif sayısı.
    public record IlanKarti(Muzayede Ilan, int TeklifSayisi)
    {
        public string Lot => Ilan.MuzayedeId.ToString("D4");

        public MuzayedeResmi? Kapak => Ilan.MuzayedeResimleri
            .OrderByDescending(r => r.KapakMi).ThenBy(r => r.Sira).FirstOrDefault();

        // Araçta "2019 · 86.000 km · Benzin · Otomatik", diğer ürünlerde "Saat · İkinci El"
        public string AltSatir
        {
            get
            {
                var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
                var arac = Ilan.AracDetaylari;
                if (arac != null)
                {
                    return $"{arac.Yil} · {arac.Km.ToString("N0", tr)} km · {arac.YakitTuru.GorunenAd()} · {arac.VitesTuru.GorunenAd()}";
                }
                return $"{Ilan.Kategori.KategoriAdi} · {Ilan.UrunDurumu.GorunenAd()}";
            }
        }
    }
}
