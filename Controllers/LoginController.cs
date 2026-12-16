using AirConServicingManagementSystem.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace AirConServicingManagementSystem.Controllers
{
    public class LoginController : Controller
    {
        private readonly DBContext _context;
        private const string UserCookie = "AirConServ_Login";
        private const string SysAdminCookie = "AirConServ_SysAdmin";

        public LoginController(DBContext context) => _context = context;

        // ============ USER LOGIN (ShopAdmin + Technician) ============
        [HttpGet]
        public async Task<IActionResult> Login()
        {
            if (HttpContext.Session.GetInt32("UserId") != null &&
                HttpContext.Session.GetString("UserRole") != "SystemAdmin")
                return RedirectByRole(HttpContext.Session.GetString("UserRole"));

            if (Request.Cookies.TryGetValue(UserCookie, out var cv) && int.TryParse(cv, out int uid))
            {
                var u = await _context.Users
                    .Include(x => x.Shop)
                    .Include(x => x.Group)
                    .Include(x => x.Technician).ThenInclude(t => t!.Group)
                    .FirstOrDefaultAsync(x => x.Id == uid && x.IsActive == true && x.IsDeleted != true);

                if (u != null && u.Role != "SystemAdmin" && ShopOk(u))
                {
                    SetSession(u);
                    return RedirectByRole(u.Role);
                }
                Response.Cookies.Delete(UserCookie);
            }
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Username and Password are required.";
                return View();
            }

            var user = await _context.Users
                .Include(x => x.Shop)
                .Include(x => x.Group)
                .Include(x => x.Technician).ThenInclude(t => t!.Group)
                .FirstOrDefaultAsync(x => x.Username == username
                    && x.PasswordHash == Hash(password)
                    && x.IsActive == true && x.IsDeleted != true);

            if (user == null || user.Role == "SystemAdmin")
            {
                await Log(null, username, null, "Login Failed", "Invalid credentials.", "Login", "Login");
                ViewBag.Error = "Invalid Username or Password.";
                return View();
            }

            if (user.Role != "ShopAdmin" && user.Role != "TechnicianGroupAccount")
            {
                await Log(user.Id, user.Username, user.Role, "Login Failed", "Unsupported role.", "Login", "Login");
                ViewBag.Error = "Your account role is not supported.";
                return View();
            }

            if (!ShopOk(user))
            {
                ViewBag.Error = "Your shop has been suspended. Contact support.";
                return View();
            }

            SetSession(user);
            await Log(user.Id, user.Username, user.Role, "Login", $"{user.Role} logged in.", "Login", "Login");

            Response.Cookies.Append(UserCookie, user.Id.ToString(), CookieOpts(TimeSpan.FromDays(1)));
            return RedirectByRole(user.Role);
        }

        // ============ SYSTEM ADMIN LOGIN ============
        [HttpGet]
        public async Task<IActionResult> SystemAdminLogin()
        {
            if (HttpContext.Session.GetInt32("SystemAdminId") != null)
                return RedirectToAction("Dashboard", "SystemAdmin");

            if (Request.Cookies.TryGetValue(SysAdminCookie, out var cv) && int.TryParse(cv, out int uid))
            {
                var u = await _context.Users
                    .FirstOrDefaultAsync(x => x.Id == uid && x.Role == "SystemAdmin"
                        && x.IsActive == true && x.IsDeleted != true);

                if (u != null)
                {
                    SetSession(u);
                    return RedirectToAction("Dashboard", "SystemAdmin");
                }
                Response.Cookies.Delete(SysAdminCookie);
            }
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> SystemAdminLogin(string username, string password)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Username and Password are required.";
                return View();
            }

            var user = await _context.Users
                .FirstOrDefaultAsync(x => x.Username == username
                    && x.PasswordHash == Hash(password)
                    && x.Role == "SystemAdmin"
                    && x.IsActive == true && x.IsDeleted != true);

            if (user == null)
            {
                await Log(null, username, "SystemAdmin", "Login Failed", "Invalid SystemAdmin credentials.", "Login", "SystemAdminLogin");
                ViewBag.Error = "Invalid SystemAdmin credentials.";
                return View();
            }

            SetSession(user);
            await Log(user.Id, user.Username, "SystemAdmin", "Login", "SystemAdmin logged in.", "Login", "SystemAdminLogin");

            Response.Cookies.Append(SysAdminCookie, user.Id.ToString(), CookieOpts(TimeSpan.FromHours(8)));
            return RedirectToAction("Dashboard", "SystemAdmin");
        }

        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            var userId = HttpContext.Session.GetInt32("UserId");
            var username = HttpContext.Session.GetString("Username");
            var role = HttpContext.Session.GetString("UserRole");

            if (userId != null)
                await Log(userId, username, role, "Logout", $"{role} logged out.", "Login", "Logout");

            bool wasSysAdmin = role == "SystemAdmin";
            HttpContext.Session.Clear();
            Response.Cookies.Delete(UserCookie);
            Response.Cookies.Delete(SysAdminCookie);

            return wasSysAdmin
                ? RedirectToAction("SystemAdminLogin", "Login")
                : RedirectToAction("Login", "Login");
        }
        private void SetSession(User user)
        {
            HttpContext.Session.SetInt32("UserId", user.Id);
            HttpContext.Session.SetString("Username", user.Username);
            HttpContext.Session.SetString("UserRole", user.Role ?? "");
            HttpContext.Session.SetString("SessionStartTime", DateTime.Now.ToString());

            if (user.ShopId != null)
                HttpContext.Session.SetInt32("ShopId", user.ShopId.Value);

            switch (user.Role)
            {
                case "SystemAdmin":
                    HttpContext.Session.SetInt32("SystemAdminId", user.Id);
                    break;

                case "ShopAdmin":
                    HttpContext.Session.SetInt32("ShopAdminId", user.Id);
                    HttpContext.Session.SetString("ShopName", user.Shop?.ShopName ?? "");
                    break;

                case "TechnicianGroupAccount": 
                    if (user.GroupId != null)
                    {
                        HttpContext.Session.SetInt32("TechnicianGroupId", user.GroupId.Value);
                        HttpContext.Session.SetString("TechnicianGroupName",
                            user.Group?.GroupName ?? "");
                        HttpContext.Session.SetString("TechnicianGroupAvatar", user.Group?.AvatarUrl ?? "");
                    }
                    break;
            }
        }
        private IActionResult RedirectByRole(string? role) => role switch
        {
            "SystemAdmin" => RedirectToAction("Dashboard", "SystemAdmin"),
            "ShopAdmin" => RedirectToAction("Dashboard", "ShopAdmin"),
            "TechnicianGroupAccount" => RedirectToAction("Index", "Appointment"),
            _ => RedirectToAction("Login", "Login")
        };
        private static bool ShopOk(User user) =>
            user.ShopId == null || (user.Shop != null && user.Shop.IsActive && !user.Shop.IsDeleted);

        private static CookieOptions CookieOpts(TimeSpan span) => new()
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Expires = DateTimeOffset.Now.Add(span),
            IsEssential = true
        };

        private async Task Log(int? userId, string? username, string? role,
            string action, string? desc, string? controller, string? actionName)
        {
            _context.ActivityLogs.Add(new ActivityLog
            {
                UserId = userId,
                Username = username,
                Role = role,
                ShopId = HttpContext.Session.GetInt32("ShopId"),
                Action = action,
                Description = desc,
                Controller = controller,
                ActionName = actionName,
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
                CreatedAt = DateTime.Now
            });
            await _context.SaveChangesAsync();
        }

        private static string Hash(string raw)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(raw)));
        }
    }
}