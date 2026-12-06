using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Pages.Yonetim.Onaylar
{
    [Authorize(Roles = "Yonetici")]
    public class IndexModel : PageModel
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly UserManager<Kullanici> _userManager;

        public IndexModel(AcikArtirmaPazaryeriDbContext context, UserManager<Kullanici> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public enum KontrolDurumu { Gecti, Kaldi, Dikkat }
        public record KontrolSonucu(string Ad, KontrolDurumu Durum, string Not);

        // Onay masası bir seferde tek ilan gösterir; sıradaki ilanlar sadece lot no olarak görünür.
        public List<int> Sira { get; set; } = new();
        public Muzayede? Ilan { get; set; }
        public DateTime? GonderilmeZamani { get; set; }
        public int? SonrakiId { get; set; }
        public List<KontrolSonucu> Kontroller { get; set; } = new();
        public int BugunOnay { get; set; }
        public int BugunRet { get; set; }
        public List<OnayKaydi> SonKararlar { get; set; } = new();

        public async Task OnGetAsync(int? id)
        {
            // İlk gelen ilk onaylanır
            Sira = await BekleyenIdleriAsync();

            var gosterilecek = id != null && Sira.Contains(id.Value) ? id.Value : Sira.FirstOrDefault();
            if (gosterilecek != 0)
            {
                Ilan = await _context.Muzayedeler
                    .Include(m => m.Kategori)
                        .ThenInclude(k => k.UstKategori)
                    .Include(m => m.Satici)
                    .Include(m => m.MuzayedeResimleri)
                    .Include(m => m.AracDetaylari)
                        .ThenInclude(a => a!.AracModeli)
                            .ThenInclude(am => am.Marka)
                    .FirstAsync(m => m.MuzayedeId == gosterilecek);

                GonderilmeZamani = await _context.OnayKayitlari
                    .Where(o => o.MuzayedeId == gosterilecek && o.Sonuc == OnaySonucu.KuyrugaAlindi)
                    .OrderByDescending(o => o.Tarih)
                    .Select(o => (DateTime?)o.Tarih)
                    .FirstOrDefaultAsync() ?? Ilan.OlusturmaZamani;

                // "Atla": sıradaki ilan, sondaysa başa döner
                var sira = Sira.IndexOf(gosterilecek);
                SonrakiId = Sira.Count > 1 ? Sira[(sira + 1) % Sira.Count] : null;

                Kontroller = await KontrolEtAsync(Ilan);
            }

            var bugun = DateTime.Today.ToUniversalTime();
            BugunOnay = await _context.OnayKayitlari.CountAsync(o => o.Tarih >= bugun && o.Sonuc == OnaySonucu.Onaylandi);
            BugunRet = await _context.OnayKayitlari.CountAsync(o => o.Tarih >= bugun && o.Sonuc == OnaySonucu.Reddedildi);

            // Satıcının "onaya gönderdi" kayıtları hariç son 5 karar
            SonKararlar = await _context.OnayKayitlari
                .Where(o => o.Sonuc != OnaySonucu.KuyrugaAlindi)
                .Include(o => o.Muzayede)
                .Include(o => o.Yonetici)
                .OrderByDescending(o => o.Tarih)
                .Take(5)
                .ToListAsync();
        }

        private Task<List<int>> BekleyenIdleriAsync() => _context.Muzayedeler
            .Where(m => m.Durum == MuzayedeDurumu.OnayBekliyor)
            .OrderBy(m => m.OlusturmaZamani)
            .Select(m => m.MuzayedeId)
            .ToListAsync();

        // İşlemden sonra sıradaki bekleyen ilana geçilir (yoksa boş masa).
        private async Task<IActionResult> SonrakineGitAsync()
        {
            var sonraki = (await BekleyenIdleriAsync()).FirstOrDefault();
            return sonraki == 0 ? RedirectToPage() : RedirectToPage(new { id = sonraki });
        }

        // Yöneticiye yardımcı otomatik kontroller (karar yine yöneticinin; otomatik onay 9. haftada)
        private async Task<List<KontrolSonucu>> KontrolEtAsync(Muzayede ilan)
        {
            var sonuc = new List<KontrolSonucu>();
            var arac = ilan.AracDetaylari;

            if (arac != null)
            {
                var vin = arac.SasiNo.Trim().ToUpperInvariant();
                var kisa = vin.Length > 13 ? $"{vin[..11]}…{vin[^2..]}" : vin;
                var hata = VinBicimHatasi(vin);
                if (hata != null)
                {
                    sonuc.Add(new("VIN biçimi", KontrolDurumu.Kaldi, $"{kisa} · {hata}"));
                }
                else if (!VinKontrolHanesiTutuyor(vin))
                {
                    // Kontrol hanesi Kuzey Amerika'da zorunlu, Avrupa'da değil; bu yüzden sadece dikkat.
                    sonuc.Add(new("VIN biçimi", KontrolDurumu.Dikkat, $"{kisa} · kontrol hanesi tutmuyor"));
                }
                else
                {
                    sonuc.Add(new("VIN biçimi", KontrolDurumu.Gecti, $"{kisa} · 17 hane, kontrol hanesi tutuyor"));
                }

                var ayniVin = await _context.AracDetaylari
                    .Where(a => a.SasiNo == arac.SasiNo && a.MuzayedeId != ilan.MuzayedeId)
                    .Select(a => a.MuzayedeId)
                    .FirstOrDefaultAsync();
                sonuc.Add(ayniVin == 0
                    ? new("VIN tekrarı", KontrolDurumu.Gecti, "Başka ilanda yok")
                    : new("VIN tekrarı", KontrolDurumu.Kaldi, $"Bu VIN Lot {ayniVin:D4}'da da var"));
            }

            var foto = ilan.MuzayedeResimleri.Count;
            sonuc.Add(foto >= 3
                ? new("Fotoğraf", KontrolDurumu.Gecti, $"{foto} fotoğraf")
                : new("Fotoğraf", KontrolDurumu.Kaldi, $"{foto} fotoğraf, en az 3 gerekli"));

            if (string.IsNullOrWhiteSpace(ilan.Baslik) || (ilan.Kategori.AracKategorisiMi && arac == null))
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Kaldi, arac == null && ilan.Kategori.AracKategorisiMi ? "Araç bilgileri eksik" : "Başlık eksik"));
            }
            else if (ilan.Aciklama.Trim().Length < 30)
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Dikkat, $"Açıklama {ilan.Aciklama.Trim().Length} karakter"));
            }
            else
            {
                sonuc.Add(new("Zorunlu alanlar", KontrolDurumu.Gecti, "Hepsi dolu"));
            }

            var kalan = ilan.BitisZamani - DateTime.UtcNow;
            sonuc.Add(kalan >= TimeSpan.FromHours(24)
                ? new("Bitiş tarihi", KontrolDurumu.Gecti, $"{(int)kalan.TotalDays} gün sonra")
                : new("Bitiş tarihi", KontrolDurumu.Dikkat, "1 günden az kaldı"));

            if (ilan.Satici.GuvenilirSaticiMi)
            {
                sonuc.Add(new("Satıcı", KontrolDurumu.Gecti, "Güvenilir satıcı"));
            }
            else
            {
                var baskaIlan = await _context.Muzayedeler.AnyAsync(m => m.SaticiId == ilan.SaticiId && m.MuzayedeId != ilan.MuzayedeId);
                sonuc.Add(new("Satıcı", KontrolDurumu.Dikkat, baskaIlan ? "Güvenilir satıcı değil" : "İlk ilanı"));
            }
            return sonuc;
        }

        // 17 karakter, I/O/Q yok
        public static string? VinBicimHatasi(string vin)
        {
            if (vin.Length != 17) return $"{vin.Length} karakter, 17 olmalı";
            if (vin.IndexOfAny(new[] { 'I', 'O', 'Q' }) >= 0) return "I, O ya da Q harfi var";
            if (!vin.All(char.IsAsciiLetterOrDigit)) return "geçersiz karakter var";
            return null;
        }

        // 9. hane kontrol hanesi: harfler sayıya çevrilir, ağırlıklarla çarpılır, toplamın 11'e kalanı (10 → X)
        public static bool VinKontrolHanesiTutuyor(string vin)
        {
            const string harfler = "ABCDEFGHJKLMNPRSTUVWXYZ";
            int[] harfDegeri = { 1, 2, 3, 4, 5, 6, 7, 8, 1, 2, 3, 4, 5, 7, 9, 2, 3, 4, 5, 6, 7, 8, 9 };
            int[] agirlik = { 8, 7, 6, 5, 4, 3, 2, 10, 0, 9, 8, 7, 6, 5, 4, 3, 2 };
            var toplam = 0;
            for (var i = 0; i < 17; i++)
            {
                var c = vin[i];
                var deger = char.IsDigit(c) ? c - '0' : harfDegeri[harfler.IndexOf(c)];
                toplam += deger * agirlik[i];
            }
            var kalan = toplam % 11;
            return vin[8] == (kalan == 10 ? 'X' : (char)('0' + kalan));
        }

        // OnayBekliyor → Aktif
        public async Task<IActionResult> OnPostOnaylaAsync(int id)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(id);
            if (muzayede == null)
            {
                return NotFound();
            }
            if (muzayede.Durum != MuzayedeDurumu.OnayBekliyor)
            {
                TempData["Mesaj"] = "Bu ilan onay beklemiyor.";
                return RedirectToPage();
            }

            muzayede.Durum = MuzayedeDurumu.Aktif;
            _context.OnayKayitlari.Add(new OnayKaydi
            {
                MuzayedeId = muzayede.MuzayedeId,
                Sonuc = OnaySonucu.Onaylandi,
                OtomatikMi = false,
                YoneticiId = _userManager.GetUserId(User)
            });
            await _context.SaveChangesAsync();

            TempData["Mesaj"] = $"\"{muzayede.Baslik}\" onaylandı ve yayına alındı.";
            return await SonrakineGitAsync();
        }

        // OnayBekliyor → Reddedildi (gerekçe zorunlu)
        public async Task<IActionResult> OnPostReddetAsync(int id, string? gerekce)
        {
            var muzayede = await _context.Muzayedeler.FindAsync(id);
            if (muzayede == null)
            {
                return NotFound();
            }
            if (muzayede.Durum != MuzayedeDurumu.OnayBekliyor)
            {
                TempData["Mesaj"] = "Bu ilan onay beklemiyor.";
                return RedirectToPage();
            }
            gerekce = gerekce?.Trim();
            if (string.IsNullOrEmpty(gerekce))
            {
                TempData["Mesaj"] = "Reddetmek için bir gerekçe seç ya da yaz.";
                return RedirectToPage(new { id });
            }
            if (gerekce.Length > 500)
            {
                gerekce = gerekce.Substring(0, 500);
            }

            muzayede.Durum = MuzayedeDurumu.Reddedildi;
            _context.OnayKayitlari.Add(new OnayKaydi
            {
                MuzayedeId = muzayede.MuzayedeId,
                Sonuc = OnaySonucu.Reddedildi,
                Gerekce = gerekce,
                OtomatikMi = false,
                YoneticiId = _userManager.GetUserId(User)
            });
            await _context.SaveChangesAsync();

            TempData["Mesaj"] = $"\"{muzayede.Baslik}\" reddedildi.";
            return await SonrakineGitAsync();
        }
    }
}
