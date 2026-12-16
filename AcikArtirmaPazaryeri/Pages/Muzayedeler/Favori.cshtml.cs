using AcikArtirmaPazaryeri.Data;
using AcikArtirmaPazaryeri.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace AcikArtirmaPazaryeri.Pages.Muzayedeler
{
    // Takip listesine ekler ya da çıkarır (yıldız düğmesi). Kendi sayfası yok, geldiği sayfaya döner.
    [Authorize]
    public class FavoriModel : PageModel
    {
        private readonly AcikArtirmaPazaryeriDbContext _context;
        private readonly UserManager<Kullanici> _userManager;

        public FavoriModel(AcikArtirmaPazaryeriDbContext context, UserManager<Kullanici> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public IActionResult OnGet(int id)
        {
            return RedirectToPage("/Muzayedeler/Detay", new { id });
        }

        public async Task<IActionResult> OnPostAsync(int id, string? returnUrl)
        {
            var kullaniciId = _userManager.GetUserId(User)!;
            var favori = await _context.Favoriler.FindAsync(kullaniciId, id);
            if (favori != null)
            {
                _context.Favoriler.Remove(favori);
            }
            else if (await _context.Muzayedeler.AnyAsync(m => m.MuzayedeId == id))
            {
                _context.Favoriler.Add(new Favori { KullaniciId = kullaniciId, MuzayedeId = id });
            }
            await _context.SaveChangesAsync();

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }
            return RedirectToPage("/Muzayedeler/Detay", new { id });
        }
    }
}
