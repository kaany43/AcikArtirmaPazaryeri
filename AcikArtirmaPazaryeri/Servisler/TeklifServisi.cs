using System.Globalization;
using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Hubs;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Servisler
{
    public record TeklifSonucu(bool Basarili, string Mesaj);

    public class TeklifServisi
    {
        private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly IHubContext<MuzayedeHub> _hub;

        // Bitişe bu kadar süre kala gelen teklif, bitişi bu kadar uzatır.
        public static readonly TimeSpan SonDakikaSuresi = TimeSpan.FromMinutes(2);

        public TeklifServisi(AcikArtirmaPazaryeriDbContext context, IHubContext<MuzayedeHub> hub)
        {
            _context = context;
            _hub = hub;
        }

        // Son 2 dakikada gelen teklif bitişi 2 dakika ileri atar; uzattıysa true döner.
        public static bool SonDakikaUzatmasi(Muzayede muzayede, DateTime simdi)
        {
            if (muzayede.BitisZamani - simdi > SonDakikaSuresi)
            {
                return false;
            }
            muzayede.BitisZamani = muzayede.BitisZamani.Add(SonDakikaSuresi);
            return true;
        }

        // Teklif verenin adı gizlenir: "Kaan Yorgun" → "K*** Y."
        public static string GizliAd(Kullanici k)
        {
            var ad = k.Ad.Length > 0 ? k.Ad.Substring(0, 1) + "***" : "***";
            var soyad = k.Soyad.Length > 0 ? " " + k.Soyad.Substring(0, 1) + "." : "";
            return ad + soyad;
        }

        // İlk teklif başlangıç fiyatından, sonrakiler güncel fiyat + minimum artıştan az olamaz.
        public static decimal EnAzTeklif(Muzayede muzayede)
        {
            if (muzayede.GuncelFiyat == null)
            {
                return muzayede.BaslangicFiyati;
            }
            return muzayede.GuncelFiyat.Value + muzayede.MinimumArtis;
        }

        // Kurallara uymayan teklifte hata mesajı döner, uyuyorsa null.
        public static string? KuralKontrol(Muzayede muzayede, string? kullaniciId, decimal tutar, DateTime simdi)
        {
            if (string.IsNullOrEmpty(kullaniciId))
            {
                return "Teklif vermek için giriş yapmalısınız.";
            }
            if (muzayede.SaticiId == kullaniciId)
            {
                return "Kendi ilanınıza teklif veremezsiniz.";
            }
            if (muzayede.Durum != MuzayedeDurumu.Aktif)
            {
                return "Bu ilan teklife açık değil.";
            }
            if (simdi < muzayede.BaslangicZamani)
            {
                return "Müzayede henüz başlamadı.";
            }
            if (simdi >= muzayede.BitisZamani)
            {
                return "Müzayede sona erdi.";
            }
            var enAz = EnAzTeklif(muzayede);
            if (tutar < enAz)
            {
                return $"Teklifiniz en az {enAz.ToString("N0", Tr)} ₺ olmalı.";
            }
            return null;
        }

        public async Task<TeklifSonucu> TeklifVerAsync(int muzayedeId, string? kullaniciId, decimal tutar)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(muzayedeId);
            if (muzayede == null)
            {
                return new TeklifSonucu(false, "İlan bulunamadı.");
            }

            var simdi = DateTime.UtcNow;
            var hata = KuralKontrol(muzayede, kullaniciId, tutar, simdi);
            if (hata != null)
            {
                return new TeklifSonucu(false, hata);
            }

            // Teklifi geçilecek kişi: şu ana kadarki en yüksek teklifin sahibi.
            var oncekiEnYuksek = await _context.Teklifler
                .Where(t => t.MuzayedeId == muzayedeId)
                .OrderByDescending(t => t.Tutar)
                .Select(t => t.KullaniciId)
                .FirstOrDefaultAsync();

            muzayede.GuncelFiyat = tutar;
            var uzatildi = SonDakikaUzatmasi(muzayede, simdi);
            var teklif = new Teklif
            {
                MuzayedeId = muzayede.MuzayedeId,
                KullaniciId = kullaniciId!,
                Tutar = tutar,
                Zaman = simdi
            };
            _context.Teklifler.Add(teklif);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateConcurrencyException)
            {
                // Biz okuduktan sonra başka biri teklif verdi, Surum değişti. Bu teklif kaydedilmez.
                return new TeklifSonucu(false, "Aynı anda başka bir teklif geldi ve fiyat değişti. Güncel fiyata bakıp tekrar deneyin.");
            }

            await CanliBildirAsync(muzayede, teklif, oncekiEnYuksek, uzatildi);

            var mesaj = $"{tutar.ToString("N0", Tr)} ₺ teklifiniz alındı.";
            if (uzatildi)
            {
                mesaj += " Son dakikada geldiği için süre 2 dakika uzadı.";
            }
            return new TeklifSonucu(true, mesaj);
        }

        // Teklif kaydedildikten sonra SignalR ile: ilanı izleyen herkese yeni fiyat ve süre,
        // teklifi geçilen kişiye de "Teklifiniz geçildi" bildirimi gönderilir.
        private async Task CanliBildirAsync(Muzayede muzayede, Teklif teklif, string? oncekiEnYuksek, bool uzatildi)
        {
            var teklifVeren = await _context.Users.FindAsync(teklif.KullaniciId);
            var teklifSayisi = await _context.Teklifler.CountAsync(t => t.MuzayedeId == muzayede.MuzayedeId);

            await _hub.Clients.Group(MuzayedeHub.GrupAdi(muzayede.MuzayedeId)).SendAsync("YeniTeklif", new
            {
                muzayedeId = muzayede.MuzayedeId,
                tutar = teklif.Tutar,
                enAzTeklif = EnAzTeklif(muzayede),
                teklifSayisi,
                teklifVeren = teklifVeren == null ? "***" : GizliAd(teklifVeren),
                zaman = teklif.Zaman,
                bitisZamani = muzayede.BitisZamani,
                uzatildi,
                // Rezerv tutarı gönderilmez; sadece karşılanıp karşılanmadığı (rezerv yoksa null).
                rezervKarsilandi = muzayede.RezervFiyati == null ? (bool?)null : MuzayedeKapatmaServisi.RezervKarsilandi(muzayede)
            });

            if (oncekiEnYuksek != null && oncekiEnYuksek != teklif.KullaniciId)
            {
                await _hub.Clients.User(oncekiEnYuksek).SendAsync("TeklifinizGecildi", new
                {
                    muzayedeId = muzayede.MuzayedeId,
                    baslik = muzayede.Baslik,
                    yeniTutar = teklif.Tutar
                });
            }
        }
    }
}
