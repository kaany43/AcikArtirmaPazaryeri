using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;

namespace AcikArtirmaPazaryeri.Tests
{
    // MuzayedeKapatmaServisi'nin kapanış kararı: Satildi / Satilmadi ve kazanan
    public class KapanisKurallariTestleri
    {
        private static Muzayede OrnekIlan(decimal? rezerv, decimal? guncelFiyat)
        {
            return new Muzayede
            {
                MuzayedeId = 1,
                SaticiId = "satici",
                Durum = MuzayedeDurumu.Aktif,
                BaslangicFiyati = 10000,
                MinimumArtis = 500,
                RezervFiyati = rezerv,
                GuncelFiyat = guncelFiyat
            };
        }

        private static Teklif EnYuksek(decimal tutar) => new Teklif { KullaniciId = "alici", Tutar = tutar };

        [Fact]
        public void TeklifYoksa_Satilmadi()
        {
            var (durum, kazanan) = MuzayedeKapatmaServisi.KapanisSonucu(OrnekIlan(null, null), null);
            Assert.Equal(MuzayedeDurumu.Satilmadi, durum);
            Assert.Null(kazanan);
        }

        [Fact]
        public void RezervsizIlan_TeklifVarsa_EnYuksekTeklifKazanir()
        {
            var (durum, kazanan) = MuzayedeKapatmaServisi.KapanisSonucu(OrnekIlan(null, 10000), EnYuksek(10000));
            Assert.Equal(MuzayedeDurumu.Satildi, durum);
            Assert.Equal("alici", kazanan);
        }

        [Fact]
        public void RezervKarsilanmadiysa_Satilmadi()
        {
            var (durum, kazanan) = MuzayedeKapatmaServisi.KapanisSonucu(OrnekIlan(20000, 19500), EnYuksek(19500));
            Assert.Equal(MuzayedeDurumu.Satilmadi, durum);
            Assert.Null(kazanan);
        }

        [Theory]
        [InlineData(20000)] // tam rezerv
        [InlineData(25000)] // rezervin üstü
        public void RezervKarsilandiysa_Satildi(decimal sonTeklif)
        {
            var (durum, kazanan) = MuzayedeKapatmaServisi.KapanisSonucu(OrnekIlan(20000, sonTeklif), EnYuksek(sonTeklif));
            Assert.Equal(MuzayedeDurumu.Satildi, durum);
            Assert.Equal("alici", kazanan);
        }

        [Theory]
        [InlineData(null, null, false)]    // teklif yok
        [InlineData(null, 10000.0, true)]  // rezervsiz, teklif var
        [InlineData(20000.0, 15000.0, false)]
        [InlineData(20000.0, 20000.0, true)]
        public void RezervGostergesi(double? rezerv, double? guncel, bool beklenen)
        {
            var ilan = OrnekIlan((decimal?)rezerv, (decimal?)guncel);
            Assert.Equal(beklenen, MuzayedeKapatmaServisi.RezervKarsilandi(ilan));
        }
    }
}
