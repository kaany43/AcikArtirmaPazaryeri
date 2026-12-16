using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;

namespace AcikArtirmaPazaryeri.Tests
{
    // Proxy teklif algoritması: fiyat en yüksek iki üst sınıra göre belirlenir.
    public class OtomatikTeklifTestleri
    {
        private static readonly DateTime Simdi = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

        // Başlangıç 10.000 ₺, artış 500 ₺
        private static Muzayede OrnekIlan(decimal? guncelFiyat = null)
        {
            return new Muzayede
            {
                MuzayedeId = 1,
                SaticiId = "satici",
                Durum = MuzayedeDurumu.Aktif,
                BaslangicFiyati = 10000,
                MinimumArtis = 500,
                GuncelFiyat = guncelFiyat,
                BaslangicZamani = Simdi.AddDays(-1),
                BitisZamani = Simdi.AddDays(1)
            };
        }

        private static OtomatikTeklif Otomatik(string kullanici, decimal ustSinir, int dakikaOnce = 10)
        {
            return new OtomatikTeklif { KullaniciId = kullanici, UstSinir = ustSinir, OlusturmaZamani = Simdi.AddMinutes(-dakikaOnce) };
        }

        [Fact]
        public void OtomatikTeklifYoksa_HicbirSeyYapilmaz()
        {
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", new List<OtomatikTeklif>());
            Assert.Empty(hamleler);
        }

        [Fact]
        public void TeklifYokken_TekOtomatikTeklif_BaslangicFiyatindanGirer()
        {
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(), null, new[] { Otomatik("ayse", 20000) });
            Assert.Equal(new OtomatikHamle("ayse", 10000), Assert.Single(hamleler));
        }

        [Fact]
        public void ElleVerilenTeklif_OtomatikTeklifCaGecilir_EnAzArtisKadar()
        {
            // Ali elle 12.000 verdi, Ayşe'nin üst sınırı 20.000: Ayşe 12.500 ile öne geçer, 20.000 görünmez.
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", new[] { Otomatik("ayse", 20000) });
            Assert.Equal(new OtomatikHamle("ayse", 12500), Assert.Single(hamleler));
        }

        [Fact]
        public void UstSinirYetmiyorsa_OtomatikTeklifVerilmez()
        {
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(20000), "ali", new[] { Otomatik("ayse", 20000) });
            Assert.Empty(hamleler);
        }

        [Fact]
        public void UstSinirEnAzTeklifeYetmiyorsa_TeklifVerilmez()
        {
            // 12.000 + 500 = 12.500 gerekir ama sınır 12.300; kural gereği en az 12.500 olmalı, teklif verilmez.
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", new[] { Otomatik("ayse", 12300) });
            Assert.Empty(hamleler);
        }

        [Fact]
        public void IkiOtomatikTeklif_YuksekOlanIkinciSiniriEnAzArtisKadarGecer()
        {
            var otomatikler = new[] { Otomatik("ayse", 20000), Otomatik("mehmet", 15000) };
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", otomatikler);

            // Önce Mehmet kendi sınırıyla girer, sonra Ayşe onu 500 ₺ geçer.
            Assert.Equal(new[] { new OtomatikHamle("mehmet", 15000), new OtomatikHamle("ayse", 15500) }, hamleler);
        }

        [Fact]
        public void IkinciSinirYakinsa_BirinciKendiUstSinirindaKalir()
        {
            // 19.800 + 500 = 20.300 > 20.000: Ayşe 20.000'de durur, Mehmet'in ayrı teklifi yazılmaz.
            var otomatikler = new[] { Otomatik("ayse", 20000), Otomatik("mehmet", 19800) };
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", otomatikler);
            Assert.Equal(new OtomatikHamle("ayse", 20000), Assert.Single(hamleler));
        }

        [Fact]
        public void EsitUstSinirda_OnceKuranKazanir()
        {
            var otomatikler = new[] { Otomatik("mehmet", 20000, dakikaOnce: 5), Otomatik("ayse", 20000, dakikaOnce: 30) };
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", otomatikler);
            Assert.Equal(new OtomatikHamle("ayse", 20000), Assert.Single(hamleler));
        }

        [Fact]
        public void LiderZatenOndeyse_KendiniGecmez()
        {
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12500), "ayse", new[] { Otomatik("ayse", 20000) });
            Assert.Empty(hamleler);
        }

        [Fact]
        public void LiderOndeyken_YeniRakipOtomatikTeklif_FiyatiYukariIter()
        {
            // Ayşe 12.500 ile önde (sınırı 20.000). Mehmet 15.000 sınırla katılınca fiyat 15.500 olur, Ayşe önde kalır.
            var otomatikler = new[] { Otomatik("ayse", 20000), Otomatik("mehmet", 15000, dakikaOnce: 1) };
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12500), "ayse", otomatikler);
            Assert.Equal(new[] { new OtomatikHamle("mehmet", 15000), new OtomatikHamle("ayse", 15500) }, hamleler);
        }

        [Fact]
        public void SaticininOtomatikTeklifiSayilmaz()
        {
            var hamleler = TeklifServisi.ProxyHesapla(OrnekIlan(12000), "ali", new[] { Otomatik("satici", 50000) });
            Assert.Empty(hamleler);
        }
    }

    // Son dakika uzatması: bitişe 2 dakika ya da daha az kala gelen teklif bitişi 2 dakika uzatır.
    public class SonDakikaUzatmasiTestleri
    {
        private static readonly DateTime Bitis = new DateTime(2026, 12, 16, 20, 0, 0, DateTimeKind.Utc);

        private static Muzayede Ilan() => new Muzayede { BitisZamani = Bitis };

        [Theory]
        [InlineData(10)]
        [InlineData(2.01)]
        public void BitiseIkiDakikadanFazlaVarsa_Uzatilmaz(double kalanDakika)
        {
            var ilan = Ilan();
            var uzadi = TeklifServisi.SonDakikaUzatmasi(ilan, Bitis.AddMinutes(-kalanDakika));
            Assert.False(uzadi);
            Assert.Equal(Bitis, ilan.BitisZamani);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(1)]
        [InlineData(0.05)]
        public void SonIkiDakikadaGelenTeklif_BitisiIkiDakikaUzatir(double kalanDakika)
        {
            var ilan = Ilan();
            var uzadi = TeklifServisi.SonDakikaUzatmasi(ilan, Bitis.AddMinutes(-kalanDakika));
            Assert.True(uzadi);
            Assert.Equal(Bitis.AddMinutes(2), ilan.BitisZamani);
        }

        [Fact]
        public void UstUsteSonDakikaTeklifleri_HerSeferindeUzatir()
        {
            var ilan = Ilan();
            TeklifServisi.SonDakikaUzatmasi(ilan, Bitis.AddSeconds(-30));
            TeklifServisi.SonDakikaUzatmasi(ilan, Bitis.AddMinutes(1));
            Assert.Equal(Bitis.AddMinutes(4), ilan.BitisZamani);
        }
    }
}
