using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;

namespace AcikArtirmaPazaryeri.Data
{
    // Örnek ilanlar için inandırıcı teklif geçmişi ve fiyat üst sınırı. Veritabanına dokunmaz, sadece hesaplar.
    public static class OrnekTeklifUretici
    {
        // Örnek alıcılar fiyatı bunun üstüne çıkarmaz: rezervin %10, rezerv yoksa başlangıcın %30 fazlası.
        public static decimal FiyatTavani(Muzayede muzayede)
        {
            var tavan = muzayede.RezervFiyati * 1.1m ?? muzayede.BaslangicFiyati * 1.3m;
            return Math.Floor(tavan / muzayede.MinimumArtis) * muzayede.MinimumArtis;
        }

        // Sıradaki örnek teklif: en az tutarın üstüne bazen 1-2 artış daha ekler, en az artışın katına yuvarlar.
        // Tavanı aşacaksa null döner.
        public static decimal? SiradakiTutar(Muzayede muzayede, decimal tavan, Random rastgele)
        {
            var artis = muzayede.MinimumArtis;
            var ekArtis = rastgele.Next(10) switch { < 6 => 0, < 9 => 1, _ => 2 };
            var enAz = Math.Ceiling(TeklifServisi.EnAzTeklif(muzayede) / artis) * artis;
            if (enAz > tavan)
            {
                return null;
            }
            return Math.Min(enAz + ekArtis * artis, tavan);
        }

        // Başlangıç ile şimdi arasına en çok "sayi" teklif üretir; tavana ulaşınca durur.
        // GuncelFiyat'ı son teklife eşitler. Teklifler zaman sırasında döner.
        public static List<Teklif> GecmisUret(Muzayede muzayede, IReadOnlyList<string> aliciIdleri, int sayi, decimal tavan,
            DateTime simdi, Random rastgele)
        {
            var teklifler = new List<Teklif>();
            var gecenSaniye = (int)Math.Min((simdi - muzayede.BaslangicZamani).TotalSeconds, int.MaxValue);
            if (gecenSaniye <= sayi)
            {
                return teklifler;   // başlamadı ya da daha yeni başladı
            }

            var saniyeler = new SortedSet<int>();
            while (saniyeler.Count < sayi)
            {
                saniyeler.Add(rastgele.Next(1, gecenSaniye));
            }

            // Bir ilanla herkes ilgilenmez: 3-7 kişi kendi arasında yarışır.
            var ilgilenenler = aliciIdleri.OrderBy(_ => rastgele.Next()).Take(rastgele.Next(3, 8)).ToList();
            foreach (var saniye in saniyeler)
            {
                var adaylar = ilgilenenler.Where(id => id != teklifler.LastOrDefault()?.KullaniciId).ToList();
                var tutar = SiradakiTutar(muzayede, tavan, rastgele);
                if (tutar == null || adaylar.Count == 0)
                {
                    break;
                }
                teklifler.Add(new Teklif
                {
                    MuzayedeId = muzayede.MuzayedeId,
                    KullaniciId = adaylar[rastgele.Next(adaylar.Count)],
                    Tutar = tutar.Value,
                    Zaman = muzayede.BaslangicZamani.AddSeconds(saniye)
                });
                muzayede.GuncelFiyat = tutar;
            }
            return teklifler;
        }
    }
}
