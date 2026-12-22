using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Pages.Satici;
using AcikArtirmaPazaryeri.Servisler;

namespace AcikArtirmaPazaryeri.Tests
{
    // OnayServisi'nin otomatik onay kuralları: her test, kusursuz bir ilanın tek bir yerini bozar.
    public class OnayKurallariTestleri
    {
        private static readonly DateTime Simdi = new(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);

        // Kontrol hanesi tutan, bilinen bir örnek şasi numarası
        private const string GecerliVin = "1HGCM82633A004352";

        private static Muzayede KusursuzUrun() => new()
        {
            MuzayedeId = 1,
            SaticiId = "satici",
            Baslik = "Örnek ürün",
            Aciklama = "Kutusu ve faturası duruyor, çok az kullanıldı.",
            BaslangicFiyati = 10000,
            BitisZamani = Simdi.AddDays(5),
            Satici = new Kullanici { GuvenilirSaticiMi = true },
            Kategori = new Kategori { KategoriAdi = "Müzik", OtomatikOnayAcikMi = true },
            MuzayedeResimleri = Enumerable.Range(0, 3).Select(i => new MuzayedeResmi { Sira = i }).ToList()
        };

        private static Muzayede KusursuzArac()
        {
            var ilan = KusursuzUrun();
            ilan.Kategori = new Kategori { KategoriAdi = "Otomobil", AracKategorisiMi = true, OtomatikOnayAcikMi = true };
            ilan.AracDetaylari = new AracDetaylari
            {
                SasiNo = GecerliVin,
                Yil = 2003,
                KasaTipi = KasaTipi.Sedan,
                AracModeli = new AracModeli { ModelAdi = "Accord", Marka = new Marka { MarkaAdi = "Honda" } },
                EkspertizKalemleri = EkleModel.Parcalar.Select(p => new EkspertizKalemi { Parca = p, Durum = ParcaDurumu.Orijinal }).ToList()
            };
            return ilan;
        }

        private static readonly VinSonucu HondaAccord = new("HONDA", "Accord", 2003, "Gasoline", null);

        private static KontrolVerisi Veri(VinSonucu? vin = null, int? ayniVin = null, decimal[]? benzerler = null) =>
            new(vin, ayniVin, benzerler ?? new decimal[] { 8000, 10000, 12000 }, true);

        private static (bool Onay, string Gerekce) Karar(Muzayede ilan, KontrolVerisi veri) =>
            OnayServisi.KararVer(OnayServisi.Kurallar(ilan, veri, Simdi));

        [Fact]
        public void KusursuzUrun_OtomatikOnaylanir() => Assert.True(Karar(KusursuzUrun(), Veri()).Onay);

        [Fact]
        public void KusursuzArac_OtomatikOnaylanir() => Assert.True(Karar(KusursuzArac(), Veri(HondaAccord)).Onay);

        [Fact]
        public void GuvenilirOlmayanSatici_KuyrugaDuser()
        {
            var ilan = KusursuzUrun();
            ilan.Satici.GuvenilirSaticiMi = false;
            var (onay, gerekce) = Karar(ilan, Veri());
            Assert.False(onay);
            Assert.Equal("Satıcı: Güvenilir satıcı değil", gerekce);
        }

        [Fact]
        public void KategorideOtomatikOnayKapaliysa_KuyrugaDuser()
        {
            var ilan = KusursuzUrun();
            ilan.Kategori.OtomatikOnayAcikMi = false;
            var (onay, gerekce) = Karar(ilan, Veri());
            Assert.False(onay);
            Assert.Equal("Kategori: Otomatik onay kapalı", gerekce);
        }

        [Fact]
        public void EksikFotograf_KuyrugaDuser()
        {
            var ilan = KusursuzUrun();
            ilan.MuzayedeResimleri = ilan.MuzayedeResimleri.Take(2).ToList();
            var (onay, gerekce) = Karar(ilan, Veri());
            Assert.False(onay);
            Assert.Contains("2 fotoğraf", gerekce);
        }

        [Fact]
        public void KisaAciklama_KuyrugaDuser()
        {
            var ilan = KusursuzUrun();
            ilan.Aciklama = "Temiz.";
            Assert.False(Karar(ilan, Veri()).Onay);
        }

        [Fact]
        public void BitiseBirGundenAzKaldiysa_KuyrugaDuser()
        {
            var ilan = KusursuzUrun();
            ilan.BitisZamani = Simdi.AddHours(23);
            Assert.False(Karar(ilan, Veri()).Onay);
        }

        // Ortanca 10.000: 3.000 ile 30.000 arası makul
        [Theory]
        [InlineData(2999, false)]
        [InlineData(3000, true)]
        [InlineData(30000, true)]
        [InlineData(30001, false)]
        public void Fiyat_BenzerIlanlaraGoreMakulAraliktaOlmali(int fiyat, bool beklenen)
        {
            var ilan = KusursuzUrun();
            ilan.BaslangicFiyati = fiyat;
            Assert.Equal(beklenen, Karar(ilan, Veri()).Onay);
        }

        [Fact]
        public void BenzerIlanAzsa_FiyatKarsilastirilamaz_KuyrugaDuser()
        {
            var (onay, gerekce) = Karar(KusursuzUrun(), Veri(benzerler: new decimal[] { 10000, 11000 }));
            Assert.False(onay);
            Assert.Contains("benzer ilan az", gerekce);
        }

        [Fact]
        public void Ortanca_TekVeCiftSayidaDegerdeDogru()
        {
            Assert.Equal(3, OnayServisi.Ortanca(new decimal[] { 100, 1, 3 }));
            Assert.Equal(2.5m, OnayServisi.Ortanca(new decimal[] { 4, 1, 2, 3 }));
        }

        [Fact]
        public void SasiBaskaMarkaGosteriyorsa_KuyrugaDuser()
        {
            var (onay, gerekce) = Karar(KusursuzArac(), Veri(new VinSonucu("FORD", "Focus", 2003, null, null)));
            Assert.False(onay);
            Assert.Contains("marka FORD", gerekce);
        }

        [Fact]
        public void SasiBaskaYilGosteriyorsa_KuyrugaDuser()
        {
            var (onay, gerekce) = Karar(KusursuzArac(), Veri(HondaAccord with { Yil = 2005 }));
            Assert.False(onay);
            Assert.Contains("yıl 2005", gerekce);
        }

        [Fact]
        public void VpicYanitVermezse_KuyrugaDuser() => Assert.False(Karar(KusursuzArac(), Veri(vin: null)).Onay);

        [Fact]
        public void AyniSasiBaskaIlandaVarsa_KuyrugaDuser() => Assert.False(Karar(KusursuzArac(), Veri(HondaAccord, ayniVin: 42)).Onay);

        [Fact]
        public void EksikEkspertiz_KuyrugaDuser()
        {
            var ilan = KusursuzArac();
            ilan.AracDetaylari!.EkspertizKalemleri.Clear();
            Assert.False(Karar(ilan, Veri(HondaAccord)).Onay);
        }

        [Fact]
        public void Motosiklette_KaportaEkspertiziAranmaz()
        {
            var ilan = KusursuzArac();
            ilan.AracDetaylari!.KasaTipi = KasaTipi.Motosiklet;
            ilan.AracDetaylari.EkspertizKalemleri.Clear();
            Assert.True(Karar(ilan, Veri(HondaAccord)).Onay);
        }

        [Fact]
        public void BirdenFazlaKontrolGecmezse_GerekcedeHepsiYazar()
        {
            var ilan = KusursuzUrun();
            ilan.Satici.GuvenilirSaticiMi = false;
            ilan.MuzayedeResimleri.Clear();
            var gerekce = Karar(ilan, Veri()).Gerekce;
            Assert.Contains("Fotoğraf", gerekce);
            Assert.Contains("Satıcı", gerekce);
        }
    }
}
