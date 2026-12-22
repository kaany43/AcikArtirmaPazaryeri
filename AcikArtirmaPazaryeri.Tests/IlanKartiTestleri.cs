using AcikArtirmaPazaryeri.Models;

namespace AcikArtirmaPazaryeri.Tests
{
    // Lot fişi ve ilan kartlarındaki özet satırları
    public class IlanKartiTestleri
    {
        private static IlanKarti AracKarti(params (string Parca, ParcaDurumu Durum)[] kalemler)
        {
            return new IlanKarti(new Muzayede
            {
                AracDetaylari = new AracDetaylari
                {
                    Km = 74000,
                    YakitTuru = YakitTuru.Benzin,
                    VitesTuru = VitesTuru.YariOtomatik,
                    EkspertizKalemleri = kalemler.Select(k => new EkspertizKalemi { Parca = k.Parca, Durum = k.Durum }).ToList()
                }
            }, 0);
        }

        [Fact]
        public void Ekspertiz_DegisenOnceBoyaliSonraYazilir()
        {
            var kart = AracKarti(("Kaput", ParcaDurumu.Orijinal), ("Arka tampon", ParcaDurumu.Boyali), ("Bagaj", ParcaDurumu.Degisen));
            Assert.Equal("Bagaj değişen, arka tampon boyalı", kart.EkspertizOzeti);
        }

        [Fact]
        public void Ekspertiz_HepsiOrijinalse_Boyasiz()
        {
            Assert.Equal("Boyasız, değişensiz", AracKarti(("Kaput", ParcaDurumu.Orijinal)).EkspertizOzeti);
        }

        [Fact]
        public void Ekspertiz_KalemYoksaNull()
        {
            Assert.Null(AracKarti().EkspertizOzeti);
        }

        [Fact]
        public void Ekspertiz_AyniDurumdaCokParcaVarsaSayiYazilir()
        {
            var kart = AracKarti(("Kaput", ParcaDurumu.Boyali), ("Tavan", ParcaDurumu.Boyali), ("Bagaj", ParcaDurumu.Boyali),
                ("Ön tampon", ParcaDurumu.Boyali), ("Sol ön kapı", ParcaDurumu.LokalBoyali), ("Sağ ön kapı", ParcaDurumu.LokalBoyali));
            Assert.Equal("4 parça boyalı, sol ön kapı ve sağ ön kapı lokal boyalı", kart.EkspertizOzeti);
        }

        [Fact]
        public void AltSatir_Arac()
        {
            var kart = AracKarti();
            Assert.Equal("74.000 km, benzin, yarı otomatik", kart.AltSatir);
            kart.Ilan.AracDetaylari!.YakitTuru = YakitTuru.LPG;
            Assert.Equal("74.000 km, LPG, yarı otomatik", kart.AltSatir);
        }

        [Fact]
        public void AltSatir_AracDegilse_KategoriVeUrunDurumu()
        {
            var ilan = new Muzayede { Kategori = new Kategori { KategoriAdi = "Saat" }, UrunDurumu = UrunDurumu.IkinciEl };
            Assert.Equal("Saat, ikinci el", new IlanKarti(ilan, 0).AltSatir);
        }
    }
}
