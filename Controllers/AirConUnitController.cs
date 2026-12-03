using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AirConServicingManagementSystem.Models;
using AirConServicingManagementSystem.ViewModels;

namespace AirConServicingManagementSystem.Controllers
{
    public class AirConUnitController : Controller
    {
        private readonly DBContext _context;

        public AirConUnitController(DBContext context)
        {
            _context = context;
        }

        // GET: Index - List all AirConUnits
        public async Task<IActionResult> Index()
        {
            var technicianId = HttpContext.Session.GetInt32("TechnicianId");

            if (technicianId == null)
            {
                return RedirectToAction("Login", "Login");
            }

            var aircons = await _context.AirConUnits
                .AsNoTracking()
                .Include(a => a.Brand)
                .Include(a => a.Model)
                .Include(a => a.Customer)
                .Include(a => a.Warranty)
                .Include(a => a.Service)
                .Where(a =>
                    (a.IsDeleted == false || a.IsDeleted == null)
                    &&
                    a.Service != null
                    &&
                    a.Service.TechnicianId == technicianId
                )
                .OrderByDescending(a => a.CreatedAt)
                .ToListAsync();

            return View(aircons);
        }

        // GET: Details
        public async Task<IActionResult> Details(int id)
        {
            var aircon = await _context.AirConUnits
                .Include(a => a.Brand)
                .Include(a => a.Model)
                .Include(a => a.Customer)
                .Include(a => a.Warranty)
                .FirstOrDefaultAsync(a => a.Id == id && a.IsDeleted != true);

            if (aircon == null) return NotFound();

            return View(aircon);
        }

        public async Task<IActionResult> Create(int serviceId)
        {
            var service = await _context.ServiceRequests
                .Include(x => x.Appointment).ThenInclude(x => x.Customer)
                .FirstOrDefaultAsync(x => x.ServiceId == serviceId);

            if (service == null) return NotFound();

            ViewBag.ServiceId = serviceId;
            ViewBag.CustomerName = service.Appointment.Customer.Name;
            ViewBag.CustomerPhone = service.Appointment.Customer.Phone;
            ViewBag.ACCount = await _context.AirConUnits.CountAsync(x => x.CustomerId == service.CustomerId);
            ViewBag.Brands = await _context.AirConBrands.Where(x => x.IsDeleted != true).ToListAsync();
            ViewBag.IsEdit = false;

            return View(new AddAirConUnitViewModel
            {
                ServiceId = serviceId,
                Items = new List<CartAirConItem>()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(AddAirConUnitViewModel model)
        {
            var service = await _context.ServiceRequests.FirstOrDefaultAsync(x => x.ServiceId == model.ServiceId);
            if (service == null) return NotFound();

            if (model.Items == null || model.Items.Count == 0)
            {
                TempData["Error"] = "Please add at least one AirCon.";
                return RedirectToAction(nameof(Create), new { serviceId = model.ServiceId });
            }

            var serials = model.Items
                .Where(x => !string.IsNullOrWhiteSpace(x.SerialNumber))
                .Select(x => x.SerialNumber.Trim().ToLower())
                .ToList();

            if (serials.Count != serials.Distinct().Count())
            {
                TempData["Error"] = "Duplicate serial numbers are not allowed.";
                return RedirectToAction(nameof(Create), new { serviceId = model.ServiceId });
            }

            foreach (var item in model.Items)
            {
                if (!await _context.AirConModels.AnyAsync(x => x.Id == item.ModelId))
                {
                    TempData["Error"] = $"Invalid AirCon Model Id: {item.ModelId}";
                    return RedirectToAction(nameof(Create), new { serviceId = model.ServiceId });
                }

                var aircon = new AirConUnit
                {
                    CustomerId = service.CustomerId,
                    BrandId = item.BrandId,
                    ModelId = item.ModelId,
                    SerialNumber = string.IsNullOrWhiteSpace(item.SerialNumber) ? null : item.SerialNumber.Trim(),
                    CapacityHp = item.CapacityHp,
                    AirConType = item.AirConType,
                    InstallationType = item.InstallationType,
                    InstallationDate = item.InstallationDate,
                    ServiceId = service.ServiceId,
                    CreatedAt = DateTime.Now,
                    IsDeleted = false
                };

                _context.AirConUnits.Add(aircon);
                await _context.SaveChangesAsync();

                if (item.InstallationType == "New" && item.ContractStartDate.HasValue && item.ContractEndDate.HasValue)
                {
                    _context.Warranties.Add(new Warranty
                    {
                        AirConId = aircon.Id,
                        StartDate = item.ContractStartDate.Value,
                        EndDate = item.ContractEndDate.Value,
                        IsActive = true
                    });
                    await _context.SaveChangesAsync();
                }
            }

            service.Status = "In Progress";
            await _context.SaveChangesAsync();

            return RedirectToAction("Complete", "TechnicianService", new { id = service.ServiceId });
        }

        public async Task<IActionResult> Edit(int serviceId)
        {
            var service = await _context.ServiceRequests
                .Include(x => x.Appointment).ThenInclude(x => x.Customer)
                .FirstOrDefaultAsync(x => x.ServiceId == serviceId);

            if (service == null) return NotFound();

            var units = await _context.AirConUnits
                .Include(x => x.Model)
                .Include(x => x.Warranty)
                .Where(x => x.ServiceId == serviceId && x.IsDeleted != true)
                .OrderBy(x => x.Id)
                .ToListAsync();

            if (units.Count == 0) return NotFound();

            ViewBag.ServiceId = serviceId;
            ViewBag.CustomerName = service.Appointment.Customer.Name;
            ViewBag.CustomerPhone = service.Appointment.Customer.Phone;
            ViewBag.ACCount = await _context.AirConUnits.CountAsync(x => x.CustomerId == service.CustomerId);
            ViewBag.Brands = await _context.AirConBrands.Where(x => x.IsDeleted != true).ToListAsync();
            ViewBag.IsEdit = true;
            ViewBag.UnitIds = units.Select(x => x.Id).ToList();

            var items = units.Select(u => new CartAirConItem
            {
                BrandId = u.BrandId,
                ModelId = u.ModelId,
                ModelName = u.Model?.ModelName,
                SerialNumber = u.SerialNumber,
                CapacityHp = u.CapacityHp,
                AirConType = u.AirConType,
                InstallationType = u.InstallationType,
                InstallationDate = u.InstallationDate,
                ContractStartDate = u.Warranty?.StartDate,
                ContractEndDate = u.Warranty?.EndDate
            }).ToList();

            return View("Create", new AddAirConUnitViewModel
            {
                ServiceId = serviceId,
                Items = items
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(AddAirConUnitViewModel model, List<int> UnitIds)
        {
            var service = await _context.ServiceRequests.FirstOrDefaultAsync(x => x.ServiceId == model.ServiceId);
            if (service == null) return NotFound();

            if (model.Items == null || model.Items.Count == 0)
            {
                TempData["Error"] = "Please add at least one AirCon.";
                return RedirectToAction(nameof(Edit), new { serviceId = model.ServiceId });
            }

            var serials = model.Items
                .Where(x => !string.IsNullOrWhiteSpace(x.SerialNumber))
                .Select(x => x.SerialNumber.Trim().ToLower())
                .ToList();

            if (serials.Count != serials.Distinct().Count())
            {
                TempData["Error"] = "Duplicate serial numbers are not allowed.";
                return RedirectToAction(nameof(Edit), new { serviceId = model.ServiceId });
            }

            var existingUnits = await _context.AirConUnits
                .Where(x => x.ServiceId == model.ServiceId && x.IsDeleted != true)
                .OrderBy(x => x.Id)
                .ToListAsync();

            for (int i = 0; i < model.Items.Count; i++)
            {
                var item = model.Items[i];

                if (!await _context.AirConModels.AnyAsync(x => x.Id == item.ModelId))
                {
                    TempData["Error"] = $"Invalid AirCon Model Id: {item.ModelId}";
                    return RedirectToAction(nameof(Edit), new { serviceId = model.ServiceId });
                }

                AirConUnit aircon;

                if (i < existingUnits.Count)
                {
                    aircon = existingUnits[i];
                    aircon.BrandId = item.BrandId;
                    aircon.ModelId = item.ModelId;
                    aircon.SerialNumber = string.IsNullOrWhiteSpace(item.SerialNumber) ? null : item.SerialNumber.Trim();
                    aircon.CapacityHp = item.CapacityHp;
                    aircon.AirConType = item.AirConType;
                    aircon.InstallationType = item.InstallationType;
                    aircon.InstallationDate = item.InstallationDate;
                    aircon.UpdatedAt = DateTime.Now;
                }
                else
                {
                    aircon = new AirConUnit
                    {
                        CustomerId = service.CustomerId,
                        BrandId = item.BrandId,
                        ModelId = item.ModelId,
                        SerialNumber = string.IsNullOrWhiteSpace(item.SerialNumber) ? null : item.SerialNumber.Trim(),
                        CapacityHp = item.CapacityHp,
                        AirConType = item.AirConType,
                        InstallationType = item.InstallationType,
                        InstallationDate = item.InstallationDate,
                        ServiceId = service.ServiceId,
                        CreatedAt = DateTime.Now,
                        IsDeleted = false
                    };
                    _context.AirConUnits.Add(aircon);
                    await _context.SaveChangesAsync();
                }

                var warranty = await _context.Warranties.FirstOrDefaultAsync(x => x.AirConId == aircon.Id);

                if (item.InstallationType == "New")
                {
                    if (warranty == null)
                    {
                        if (item.ContractStartDate.HasValue && item.ContractEndDate.HasValue)
                        {
                            _context.Warranties.Add(new Warranty
                            {
                                AirConId = aircon.Id,
                                StartDate = item.ContractStartDate.Value,
                                EndDate = item.ContractEndDate.Value,
                                IsActive = true
                            });
                        }
                    }
                    else
                    {
                        warranty.StartDate = item.ContractStartDate ?? warranty.StartDate;
                        warranty.EndDate = item.ContractEndDate ?? warranty.EndDate;
                        warranty.IsActive = true;
                    }
                }
                else if (warranty != null)
                {
                    warranty.IsActive = false;
                }
            }

            if (existingUnits.Count > model.Items.Count)
            {
                var toRemove = existingUnits.Skip(model.Items.Count).ToList();
                foreach (var u in toRemove)
                {
                    u.IsDeleted = true;
                    u.DeletedAt = DateTime.Now;
                }
            }

            await _context.SaveChangesAsync();

            return RedirectToAction("Complete", "TechnicianService", new { id = model.ServiceId });
        }

        public async Task<IActionResult> Delete(
    int id,
    int serviceId)
        {
            var aircon = await _context.AirConUnits
                .Include(x => x.Customer)
                .Include(x => x.Brand)
                .Include(x => x.Model)
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.IsDeleted != true);


            if (aircon == null)
                return NotFound();

            ViewBag.TotalQuantity =
            await _context.AirConUnits
            .CountAsync(x =>
                x.CustomerId == aircon.CustomerId &&
                x.BrandId == aircon.BrandId &&
                x.ModelId == aircon.ModelId &&
                x.InstallationType == aircon.InstallationType &&
                x.IsDeleted == false);

            ViewBag.ServiceId = serviceId;


            return View(aircon);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(
            int id,
            int RemoveQuantity,
            int serviceId)
        {

            Console.WriteLine($"Id = {id}");
            Console.WriteLine($"RemoveQuantity = {RemoveQuantity}");
            Console.WriteLine($"ServiceId = {serviceId}");

            var aircon = await _context.AirConUnits
                .FirstOrDefaultAsync(x =>
                    x.Id == id &&
                    x.IsDeleted != true);



            if (aircon == null)
                return NotFound();



            // Find all matching AirCon Units

            var units = await _context.AirConUnits
                .Where(x =>
                    x.CustomerId == aircon.CustomerId &&
                    x.BrandId == aircon.BrandId &&
                    x.ModelId == aircon.ModelId &&
                    x.InstallationType == aircon.InstallationType &&
                    x.IsDeleted == false)
                .OrderByDescending(x => x.Id)
                .Take(RemoveQuantity)
                .ToListAsync();

            Console.WriteLine($"Found Units = {units.Count}");
            // Soft Delete Selected Quantity

            foreach (var item in units)
            {
                item.IsDeleted = true;
                item.DeletedAt = DateTime.Now;

                var warranty = await _context.Warranties
                    .FirstOrDefaultAsync(x => x.AirConId == item.Id);

                if (warranty != null)
                {
                    warranty.IsActive = false;
                }
            }

            await _context.SaveChangesAsync();
            Console.WriteLine("Deleted Successfully");


            return RedirectToAction(
                "Complete",
                "TechnicianService",
                new
                {
                    id = serviceId
                });

        }

        // AJAX: Get Models by Brand
        [HttpGet]
        public async Task<JsonResult> GetModelsByBrand(int brandId)
        {
            var models = await _context.AirConModels
                .Where(m => m.BrandId == brandId && m.IsDeleted != true)
                .Select(m => new { id = m.Id, modelName = m.ModelName })
                .ToListAsync();

            return Json(models);
        }
    }
}
