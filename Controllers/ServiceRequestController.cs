using AirConServicingManagementSystem.Models;
using AirConServicingManagementSystem.ViewsModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;

namespace AirConServicingManagementSystem.Controllers
{
    public class ServiceRequestController : Controller
    {
        private readonly DBContext _context;

        public ServiceRequestController(DBContext context)
        {
            _context = context;
        }

        //public async Task<IActionResult> Create(int appointmentId)
        //{
        //    var appointment = await _context.Appointments
        //        .Include(a => a.Customer)
        //        .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId);

        //    if (appointment == null)
        //        return NotFound();

        //    ViewBag.AppointmentId = appointmentId;
        //    ViewBag.CustomerName = appointment.Customer.Name;
        //    ViewBag.CustomerId = appointment.CustomerId;
        //    ViewBag.Location = appointment.Location;

        //    return View();
        //}
        public async Task<IActionResult> Index()
        {
            int technicianId =
                HttpContext.Session.GetInt32("TechnicianId") ?? 0;

            if (technicianId == 0)
            {
                return RedirectToAction("Login", "Login");
            }

            var services = await _context.ServiceRequests

                .Include(x => x.ServiceRecords)
                    .ThenInclude(x => x.Payments)

                .Include(x => x.Customer)

                .Include(x => x.AirConUnits)

                .Where(x =>
                    x.TechnicianId == technicianId
                )

                .Select(x => new ServiceRequestCreateVM
                {
                    ServiceRequest = x,

                    AirCons = _context.AirConUnits
                        .Where(a =>
                            a.CustomerId == x.CustomerId)
                        .ToList()
                })

                .OrderByDescending(x =>
                    x.ServiceRequest.RequestedAt)

                .ToListAsync();

            return View(services);
        }
        public async Task<IActionResult> Create(int? appointmentId)
        {
            var groupId = HttpContext.Session.GetInt32("TechnicianGroupId");
            var role = HttpContext.Session.GetString("UserRole");

            if (groupId == null || role != "TechnicianGroupAccount")
                return RedirectToAction("Login", "Login");

            ViewBag.Customers = await _context.Customers
                .Where(c => c.IsDeleted != true)
                .ToListAsync();

            var model = new ServiceRequest();

            if (appointmentId.HasValue)
            {
                var appointment = await _context.Appointments
                    .Include(a => a.Customer)
                    .Include(a => a.Technician)
                    .FirstOrDefaultAsync(a => a.AppointmentId == appointmentId.Value);

                if (appointment == null)
                    return NotFound();

                if (appointment.GroupId != groupId.Value)
                {
                    TempData["ErrorMessage"] = "This job is not assigned to your group.";
                    return RedirectToAction("Index", "Appointment");
                }

                var existing = await _context.ServiceRequests
                    .FirstOrDefaultAsync(x => x.AppointmentId == appointmentId.Value && x.Status != "Cancelled");

                if (existing != null)
                    return RedirectToAction("Create", "AirConUnit", new { serviceId = existing.ServiceId });

                ViewBag.Appointment = appointment;

                model.CustomerId = appointment.CustomerId;
                model.TechnicianId = appointment.TechnicianId ?? 0;
                model.Location = appointment.Location;
                model.Notes = appointment.Notes;
                model.AppointmentId = appointment.AppointmentId;
                model.Status = "Assigned";
                model.ServiceType = "Normal";

                ViewBag.AppointmentId = appointmentId;
                ViewBag.ServiceId = existing?.ServiceId;
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ServiceRequest model, int? appointmentId)
        {
            var id = appointmentId ?? model.AppointmentId;

            var appointment = await _context.Appointments
                .FirstOrDefaultAsync(a => a.AppointmentId == id);

            if (appointment == null)
                return NotFound();

            var serviceRequest = await _context.ServiceRequests
                .FirstOrDefaultAsync(x => x.AppointmentId == id);

            if (serviceRequest == null)
            {
                serviceRequest = new ServiceRequest
                {
                    AppointmentId = id,
                    CustomerId = appointment.CustomerId,
                    TechnicianId = appointment.TechnicianId,
                    Location = appointment.Location,
                    Notes = appointment.Notes,
                    ServiceType = model.ServiceType ?? "Normal",
                    Status = "In Progress",
                    PaymentStatus = "Unpaid",
                    RequestedAt = DateTime.Now
                };
                _context.ServiceRequests.Add(serviceRequest);
            }
            else
            {
                serviceRequest.CustomerId = appointment.CustomerId;
                serviceRequest.TechnicianId = appointment.TechnicianId;
                serviceRequest.Location = appointment.Location;
                serviceRequest.Notes = appointment.Notes;
                serviceRequest.ServiceType = model.ServiceType ?? "Normal";
                serviceRequest.Status = "In Progress";
                serviceRequest.PaymentStatus = "Unpaid";
            }

            appointment.Status = "In Progress";

            var schedule = await _context.TechnicianSchedulePlans
                .FirstOrDefaultAsync(x =>
                    x.TechnicianId == appointment.TechnicianId &&
                    x.CustomerId == appointment.CustomerId &&
                    x.PlannedDate.Date == appointment.ScheduledDate.Date &&
                    x.PlanType == "Service");

            if (schedule != null)
                schedule.Status = "In Progress";

            await _context.SaveChangesAsync();

            return RedirectToAction("Create", "AirConUnit", new { serviceId = serviceRequest.ServiceId });
        }

        public async Task<IActionResult> Details(int appointmentId)
        {
            var service = await _context.ServiceRequests
                .Include(x => x.Customer)
                .Include(x => x.Technician)

                .Include(x => x.AirConUnits)
                    .ThenInclude(x => x.Brand)

                .Include(x => x.AirConUnits)
                    .ThenInclude(x => x.Model)

                .FirstOrDefaultAsync(x =>
                    x.AppointmentId == appointmentId);

            if (service == null)
            {
                return NotFound();
            }


            // ==========================================
            // GET ALL SERVICE RECORDS
            // ==========================================

            var record = await _context.ServiceRecords
                .Where(x =>
                    x.ServiceRequestId == service.ServiceId &&
                    x.IsDeleted != true)

                .Include(x => x.ServiceRecordUnits)
                    .ThenInclude(x => x.AirConUnit)
                        .ThenInclude(x => x.Brand)

                .Include(x => x.ServiceRecordUnits)
                    .ThenInclude(x => x.AirConUnit)
                        .ThenInclude(x => x.Model)

                .Include(x => x.ServiceParts)

                .Include(x => x.ServiceCharges)

                .Include(x => x.ServiceExpenses)

                .OrderBy(x => x.CreatedAt)

                .ToListAsync();


            // ==========================================
            // PAYMENT
            // ==========================================

            var payments = await _context.Payments
                .Where(x =>
                    x.ServiceRecord.ServiceRequestId == service.ServiceId &&
                    x.IsDeleted == false)

                .OrderByDescending(x => x.PaymentDate)

                .ToListAsync();


            // ==========================================
            // VIEWBAG
            // ==========================================

            ViewBag.Records = record;

            ViewBag.Payments = payments;

            ViewBag.Payment =
                payments.FirstOrDefault();


            return View(service);
        }
        public async Task<IActionResult> GetAirConsByCustomer(int customerId)
        {
            var aircons = await _context.AirConUnits
                .Where(a => a.CustomerId == customerId && a.IsDeleted != true)
                .Include(a => a.Brand)
                .Include(a => a.Model)
                .Select(a => new
                {
                    id = a.Id,
                    brand = a.Brand.BrandName,
                    model = a.Model.ModelName
                })
                .ToListAsync();

            return Json(aircons);
        }
        public async Task<IActionResult> MyRequests()
        {
            int customerId = HttpContext.Session.GetInt32("CustomerId") ?? 0;

            var data = await _context.ServiceRequests
                .Include(s => s.Technician)
                .Include(s => s.AirConUnits)
                    .ThenInclude(a => a.Brand)
                .Include(s => s.AirConUnits)
                    .ThenInclude(a => a.Model)
                .Include(s => s.AirConUnits)
                    .ThenInclude(a => a.Warranty)
                .Where(s => s.CustomerId == customerId)
                .OrderByDescending(s => s.RequestedAt)
                .ToListAsync();

            return View(data);
        }
        public async Task<IActionResult> Warranty()
        {
            int customerId = HttpContext.Session.GetInt32("CustomerId") ?? 0;

            var data = await _context.Warranties
                .Include(w => w.AirCon)
                    .ThenInclude(a => a.Brand)
                .Include(w => w.AirCon)
                    .ThenInclude(a => a.Model)
                .Where(w => w.AirCon.CustomerId == customerId)
                .ToListAsync();

            return View(data);
        }

        public async Task<IActionResult> History()
        {
            // Customer login session
            int customerId = HttpContext.Session.GetInt32("CustomerId") ?? 0;

            if (customerId == 0)
                return RedirectToAction("Login", "Login");

            var records = await _context.ServiceRecords
                .Include(r => r.Technician)
                .Include(s => s.ServiceRecordUnits)
                    .ThenInclude(s => s.AirConUnit)
                .Where(r =>
                    r.CustomerId == customerId &&
                    r.IsDeleted != true)
                .OrderByDescending(r => r.ServiceDate)
                .ToListAsync();

            return View(records);
        }
    }

}
