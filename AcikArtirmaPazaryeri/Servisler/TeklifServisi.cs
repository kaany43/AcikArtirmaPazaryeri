using System.Globalization;
using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Hubs;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Servisler
{
    public record TeklifSonucu(bool Basarili, string Mesaj);

    // Proxy algoritmasının verdiği karar: bu kullanıcı adına bu tutarda otomatik teklif verilecek.
    public record OtomatikHamle(string KullaniciId, decimal Tutar);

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

        // Proxy teklif algoritması. Fiyat, en yüksek iki üst sınıra göre belirlenir:
        // en yüksek üst sınırı olan kazanır ve rakibini (ikinci üst sınır ya da şu anki teklif) en az artış kadar geçer,
        // ama kendi üst sınırını aşmaz. Eşit üst sınırda önce kuran kazanır.
        // Kaybeden tarafın üst sınırı teklif olarak yazılmaz; sınırlar kimseye gösterilmez.
        public static List<OtomatikHamle> ProxyHesapla(Muzayede muzayede, string? liderId, IEnumerable<OtomatikTeklif> otomatikler)
        {
            var hamleler = new List<OtomatikHamle>();
            var sirali = otomatikler
                .Where(o => o.KullaniciId != muzayede.SaticiId)
                .OrderByDescending(o => o.UstSinir)
                .ThenBy(o => o.OlusturmaZamani)
                .ToList();
            if (sirali.Count == 0)
            {
                return hamleler;
            }

            var birinci = sirali[0];
            var ikinci = sirali.Count > 1 ? sirali[1] : null;

            // Birincinin geçmesi gereken tutar: ikinci üst sınır ve (lider başkasıysa) şu anki teklif.
            decimal? rakip = ikinci?.UstSinir;
            if (muzayede.GuncelFiyat != null && liderId != birinci.KullaniciId)
            {
                rakip = rakip == null ? muzayede.GuncelFiyat : Math.Max(rakip.Value, muzayede.GuncelFiyat.Value);
            }

            var hedef = rakip == null
                ? muzayede.BaslangicFiyati
                : Math.Min(birinci.UstSinir, rakip.Value + muzayede.MinimumArtis);

            if (liderId == birinci.KullaniciId)
            {
                // Zaten önde: sadece başka bir otomatik teklif fiyatı yukarı itiyorsa artırır.
                if (muzayede.GuncelFiyat != null && hedef <= muzayede.GuncelFiyat.Value)
                {
                    return hamleler;
                }
            }
            else if (hedef < EnAzTeklif(muzayede))
            {
                // Üst sınır yetmiyor, birinci bile geçemiyor.
                return hamleler;
            }

            hamleler.Add(new OtomatikHamle(birinci.KullaniciId, hedef));
            return hamleler;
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

            // Başka bir alıcının otomatik teklifi varsa hemen devreye girer.
            var lider = await OtomatikTeklifleriIsletAsync(muzayede);

            var mesaj = $"{tutar.ToString("N0", Tr)} ₺ teklifiniz alındı.";
            if (lider != null && lider != kullaniciId)
            {
                mesaj += $" Ama başka bir alıcının otomatik teklifi sizi hemen geçti. Güncel teklif {muzayede.GuncelFiyat!.Value.ToString("N0", Tr)} ₺.";
            }
            else if (uzatildi)
            {
                mesaj += " Son dakikada geldiği için süre 2 dakika uzadı.";
            }
            return new TeklifSonucu(true, mesaj);
        }

        // Otomatik teklif kurar ya da üst sınırını değiştirir, sonra algoritmayı hemen çalıştırır.
        public async Task<TeklifSonucu> OtomatikTeklifKurAsync(int muzayedeId, string? kullaniciId, decimal ustSinir)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(muzayedeId);
            if (muzayede == null)
            {
                return new TeklifSonucu(false, "İlan bulunamadı.");
            }

            // Üst sınır da normal teklifle aynı kurallara uyar (giriş, kendi ilanı değil, süre, en az tutar).
            var hata = KuralKontrol(muzayede, kullaniciId, ustSinir, DateTime.UtcNow);
            if (hata != null)
            {
                return new TeklifSonucu(false, hata.Replace("Teklifiniz", "Üst sınırınız"));
            }

            var otomatik = await _context.OtomatikTeklifler
                .FirstOrDefaultAsync(o => o.MuzayedeId == muzayedeId && o.KullaniciId == kullaniciId);
            if (otomatik == null)
            {
                otomatik = new OtomatikTeklif { MuzayedeId = muzayedeId, KullaniciId = kullaniciId! };
                _context.OtomatikTeklifler.Add(otomatik);
            }
            otomatik.UstSinir = ustSinir;
            otomatik.OlusturmaZamani = DateTime.UtcNow;
            await _context.SaveChangesAsync();

            var lider = await OtomatikTeklifleriIsletAsync(muzayede);

            var mesaj = $"Otomatik teklifiniz kuruldu, üst sınır {ustSinir.ToString("N0", Tr)} ₺.";
            if (lider == kullaniciId)
            {
                mesaj += $" Şu an en yüksek teklif sizde: {muzayede.GuncelFiyat!.Value.ToString("N0", Tr)} ₺.";
            }
            else if (lider != null)
            {
                mesaj += $" Ama daha yüksek bir otomatik teklif var, güncel teklif {muzayede.GuncelFiyat!.Value.ToString("N0", Tr)} ₺.";
            }
            return new TeklifSonucu(true, mesaj);
        }

        public async Task OtomatikTeklifIptalAsync(int muzayedeId, string? kullaniciId)
        {
            await _context.OtomatikTeklifler
                .Where(o => o.MuzayedeId == muzayedeId && o.KullaniciId == kullaniciId)
                .ExecuteDeleteAsync();
        }

        // Otomatik teklifleri çalıştırır ve teklifleri kaydedip yayınlar. En yüksek teklif sahibini döner.
        private async Task<string?> OtomatikTeklifleriIsletAsync(Muzayede muzayede)
        {
            // Aynı anda başka bir teklif gelirse (Surum değişir) güncel fiyatla yeniden hesaplanır.
            for (var deneme = 0; deneme < 3; deneme++)
            {
                var lider = await _context.Teklifler
                    .Where(t => t.MuzayedeId == muzayede.MuzayedeId)
                    .OrderByDescending(t => t.Tutar)
                    .Select(t => t.KullaniciId)
                    .FirstOrDefaultAsync();

                var simdi = DateTime.UtcNow;
                if (muzayede.Durum != MuzayedeDurumu.Aktif || simdi >= muzayede.BitisZamani)
                {
                    return lider;
                }

                var otomatikler = await _context.OtomatikTeklifler
                    .Where(o => o.MuzayedeId == muzayede.MuzayedeId)
                    .AsNoTracking()
                    .ToListAsync();
                var hamleler = ProxyHesapla(muzayede, lider, otomatikler);
                if (hamleler.Count == 0)
                {
                    return lider;
                }

                var teklifler = new List<Teklif>();
                foreach (var hamle in hamleler)
                {
                    var teklif = new Teklif
                    {
                        MuzayedeId = muzayede.MuzayedeId,
                        KullaniciId = hamle.KullaniciId,
                        Tutar = hamle.Tutar,
                        Zaman = simdi,
                        OtomatikMi = true
                    };
                    teklifler.Add(teklif);
                    _context.Teklifler.Add(teklif);
                }
                muzayede.GuncelFiyat = hamleler[^1].Tutar;
                var uzatildi = SonDakikaUzatmasi(muzayede, simdi);

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    foreach (var t in teklifler)
                    {
                        _context.Entry(t).State = EntityState.Detached;
                    }
                    await _context.Entry(muzayede).ReloadAsync();
                    continue;
                }

                var oncekiLider = lider;
                foreach (var t in teklifler)
                {
                    await CanliBildirAsync(muzayede, t, oncekiLider, uzatildi && t == teklifler[^1]);
                    oncekiLider = t.KullaniciId;
                }
                return hamleler[^1].KullaniciId;
            }
            return null;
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
                otomatik = teklif.OtomatikMi,
                zaman = teklif.Zaman,
                bitisZamani = muzayede.BitisZamani,
                uzatildi,
                // Rezerv tutarı gönderilmez; sadece karşılanıp karşılanmadığı (rezerv yoksa null).
                rezervKarsilandi = muzayede.RezervFiyati == null ? (bool?)null : MuzayedeKapatmaServisi.RezervKarsilandi(muzayede)
            });

            // Ana sayfa ve liste için kısa özet
            await _hub.Clients.Group(MuzayedeHub.GenelGrup).SendAsync("GenelTeklif", new
            {
                muzayedeId = muzayede.MuzayedeId,
                baslik = muzayede.Baslik,
                tutar = teklif.Tutar,
                teklifSayisi,
                zaman = teklif.Zaman,
                bitisZamani = muzayede.BitisZamani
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

            // Otomatik teklif sahibini yeniden öne geçirdiyse sayfasındaki rozet "ÖNDESİN"e dönsün.
            if (teklif.OtomatikMi)
            {
                await _hub.Clients.User(teklif.KullaniciId).SendAsync("OtomatikTeklifinizOnde", new
                {
                    muzayedeId = muzayede.MuzayedeId
                });
            }
        }
    }
}
