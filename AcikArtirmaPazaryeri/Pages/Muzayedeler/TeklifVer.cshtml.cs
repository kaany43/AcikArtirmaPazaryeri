using AcikArtirmaPazaryeri.Models;
using AcikArtirmaPazaryeri.Servisler;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace AcikArtirmaPazaryeri.Pages.Muzayedeler
{
    // Detay sayfasındaki teklif formu buraya gönderilir. Kendi sayfası yok, sonuç detay sayfasında gösterilir.
    [Authorize]
    [EnableRateLimiting("teklif")]
    public class TeklifVerModel : PageModel
    {
        private readonly TeklifServisi _teklifServisi;
        private readonly UserManager<Kullanici> _userManager;

        public TeklifVerModel(TeklifServisi teklifServisi, UserManager<Kullanici> userManager)
        {
            _teklifServisi = teklifServisi;
            _userManager = userManager;
        }

        public IActionResult OnGet(int id)
        {
            return RedirectToPage("/Muzayedeler/Detay", new { id });
        }

        public async Task<IActionResult> OnPostAsync(int id, int tutar)
        {
            var sonuc = await _teklifServisi.TeklifVerAsync(id, _userManager.GetUserId(User), tutar);
            TempData["TeklifMesaj"] = sonuc.Mesaj;
            TempData["TeklifBasarili"] = sonuc.Basarili;
            return RedirectToPage("/Muzayedeler/Detay", new { id });
        }

        // 8. hafta: otomatik (proxy) teklif. Aynı rate limiting kuralı burada da geçerli.
        public async Task<IActionResult> OnPostOtomatikAsync(int id, int ustSinir)
        {
            var sonuc = await _teklifServisi.OtomatikTeklifKurAsync(id, _userManager.GetUserId(User), ustSinir);
            TempData["TeklifMesaj"] = sonuc.Mesaj;
            TempData["TeklifBasarili"] = sonuc.Basarili;
            return RedirectToPage("/Muzayedeler/Detay", new { id });
        }

        public async Task<IActionResult> OnPostOtomatikIptalAsync(int id)
        {
            await _teklifServisi.OtomatikTeklifIptalAsync(id, _userManager.GetUserId(User));
            TempData["TeklifMesaj"] = "Otomatik teklifiniz kapatıldı. Verilmiş teklifler geçerli kalır.";
            TempData["TeklifBasarili"] = true;
            return RedirectToPage("/Muzayedeler/Detay", new { id });
        }
    }
}
