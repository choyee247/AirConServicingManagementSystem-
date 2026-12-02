using AirConServicingManagementSystem.Models;

namespace AirConServicingManagementSystem.ViewsModels
{
    public class ShopAdminDashboardViewModel
    {
        public string ShopName { get; set; } = "";
        public string AdminName { get; set; } = "";
        public DateTime CurrentDateTime { get; set; } = DateTime.Now;

        public int TotalTechnicians { get; set; }
        public int AvailableTechnicians { get; set; }
        public int BusyTechnicians { get; set; }
        public int OnLeaveTechnicians { get; set; }

        public int TotalCustomers { get; set; }
        public int TotalGroups { get; set; }

        public int TotalAppointments { get; set; }
        public int TodayAppointments { get; set; }
        public int PendingAppointments { get; set; }
        public int CompletedAppointments { get; set; }

        public int TotalServiceRecords { get; set; }

        public int NewComplaints { get; set; }
        public int InProgressComplaints { get; set; }
        public int ResolvedComplaints { get; set; }

        public double AverageRating { get; set; }

        public List<Technician> Technicians { get; set; } = new();
        public List<CustomerFeedback> RecentFeedbacks { get; set; } = new();
        public List<Complaint> RecentComplaints { get; set; } = new();
        public List<Appointment> RecentAppointments { get; set; } = new();
    }
}