using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;

namespace AcikArtirmaPazaryeri.Tests
{
    // Örnek teklif geçmişi ve canlı hareketin fiyat sınırı. Üretim rastgele olduğu için her kural 200 farklı tohumla denenir.
    public class OrnekTeklifTestleri
    {
        private const int DenemeSayisi = 200;
        private static readonly DateTime Simdi = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        private static readonly string[] Alicilar = Enumerable.Range(1, 20).Select(i => $"alici{i}").ToArray();

        private static Muzayede Ilan(decimal baslangic = 640000, decimal artis = 5000, decimal? rezerv = 760000, double baslayaliSaat = 26)
        {
            return new Muzayede
            {
                MuzayedeId = 7,
                SaticiId = "satici",
                Durum = MuzayedeDurumu.Aktif,
                BaslangicFiyati = baslangic,
                MinimumArtis = artis,
                RezervFiyati = rezerv,
                BaslangicZamani = Simdi.AddHours(-baslayaliSaat),
                BitisZamani = Simdi.AddHours(48)
            };
        }

        private static IEnumerable<(Muzayede Ilan, List<Teklif> Teklifler, decimal Tavan)> Denemeler(int sayi = 20)
        {
            for (var tohum = 0; tohum < DenemeSayisi; tohum++)
            {
                var ilan = Ilan();
                var tavan = OrnekTeklifUretici.FiyatTavani(ilan);
                yield return (ilan, OrnekTeklifUretici.GecmisUret(ilan, Alicilar, sayi, tavan, Simdi, new Random(tohum)), tavan);
            }
        }

        [Fact]
        public void Gecmis_HerTeklifEnAzArtisKuralinaUyar()
        {
            foreach (var (_, teklifler, _) in Denemeler())
            {
                var ilan = Ilan();
                foreach (var t in teklifler)
                {
                    Assert.Null(TeklifServisi.KuralKontrol(ilan, t.KullaniciId, t.Tutar, t.Zaman));
                    ilan.GuncelFiyat = t.Tutar;
                }
            }
        }

        [Fact]
        public void Gecmis_ZamanSirasindaVeBaslangicIleSimdiArasinda()
        {
            foreach (var (ilan, teklifler, _) in Denemeler())
            {
                Assert.All(teklifler, t => Assert.InRange(t.Zaman, ilan.BaslangicZamani, Simdi));
                Assert.All(teklifler.Zip(teklifler.Skip(1)), c => Assert.True(c.First.Zaman < c.Second.Zaman));
            }
        }

        [Fact]
        public void Gecmis_UstSiniriAsmaz()
        {
            foreach (var (_, teklifler, tavan) in Denemeler(sayi: 500))
            {
                Assert.NotEmpty(teklifler);
                Assert.All(teklifler, t => Assert.True(t.Tutar <= tavan));
            }
        }

        [Fact]
        public void Gecmis_AyniKisiUstUsteTeklifVermez()
        {
            foreach (var (_, teklifler, _) in Denemeler())
            {
                Assert.All(teklifler.Zip(teklifler.Skip(1)), c => Assert.NotEqual(c.First.KullaniciId, c.Second.KullaniciId));
            }
        }

        [Fact]
        public void Gecmis_GuncelFiyatSonTeklifeEsitVeTutarlarYuvarlak()
        {
            foreach (var (ilan, teklifler, _) in Denemeler())
            {
                Assert.Equal(teklifler[^1].Tutar, ilan.GuncelFiyat);
                Assert.All(teklifler, t => Assert.Equal(0, t.Tutar % ilan.MinimumArtis));
            }
        }

        [Fact]
        public void Gecmis_BaslamamisIlandaTeklifYok()
        {
            var ilan = Ilan(baslayaliSaat: -3);
            Assert.Empty(OrnekTeklifUretici.GecmisUret(ilan, Alicilar, 10, 800000, Simdi, new Random(1)));
            Assert.Null(ilan.GuncelFiyat);
        }

        [Theory]
        [InlineData(760000, 835000)]   // rezervin %10 fazlası (836.000), artışın katına inilir
        [InlineData(null, 830000)]     // rezerv yoksa başlangıcın %30 fazlası (832.000)
        public void FiyatTavani_RezerveGore(int? rezerv, int beklenen)
        {
            Assert.Equal(beklenen, OrnekTeklifUretici.FiyatTavani(Ilan(rezerv: rezerv)));
        }

        [Fact]
        public void SiradakiTutar_TavanaUlasincaNull()
        {
            var ilan = Ilan();
            ilan.GuncelFiyat = 835000;
            Assert.Null(OrnekTeklifUretici.SiradakiTutar(ilan, 835000, new Random(1)));
            ilan.GuncelFiyat = 830000;
            Assert.Equal(835000, OrnekTeklifUretici.SiradakiTutar(ilan, 835000, new Random(1)));
        }

        [Fact]
        public void Agirlik_BitisiYakinIlandaDahaYuksek()
        {
            Assert.True(OrnekHareketServisi.Agirlik(TimeSpan.FromHours(1)) > 10 * OrnekHareketServisi.Agirlik(TimeSpan.FromDays(5)));
        }
    }
}
