using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace AirConServicingManagementSystem.Models;

public partial class ServiceRequest
{
    [Key]
    public int ServiceId { get; set; }

    public int CustomerId { get; set; }

    public int? TechnicianId { get; set; }

    [StringLength(100)]
    public string ServiceType { get; set; } = null!;

    public bool IsUrgent { get; set; }

    [StringLength(50)]
    public string Status { get; set; } = null!;

    [Column(TypeName = "datetime")]
    public DateTime RequestedAt { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? CompletedAt { get; set; }

    [StringLength(255)]
    public string Location { get; set; } = null!;

    [Column(TypeName = "decimal(18, 2)")]
    public decimal? Fee { get; set; }

    [StringLength(50)]
    public string PaymentStatus { get; set; } = null!;

    [StringLength(500)]
    public string? Notes { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreatedAt { get; set; }

    public bool IsWarrantyApplied { get; set; }

    public bool IsFreeService { get; set; }

    [Column(TypeName = "decimal(18, 2)")]
    public decimal DiscountAmount { get; set; }

    public int? AppointmentId { get; set; }

    public int? ShopId { get; set; }

    [InverseProperty("Service")]
    public virtual ICollection<AirConUnit> AirConUnits { get; set; } = new List<AirConUnit>();

    [ForeignKey("AppointmentId")]
    [InverseProperty("ServiceRequests")]
    public virtual Appointment? Appointment { get; set; }

    [InverseProperty("ServiceRequest")]
    public virtual ICollection<Complaint> Complaints { get; set; } = new List<Complaint>();

    [ForeignKey("CustomerId")]
    [InverseProperty("ServiceRequests")]
    public virtual Customer Customer { get; set; } = null!;

    [InverseProperty("ServiceRequest")]
    public virtual ICollection<CustomerFeedback> CustomerFeedbacks { get; set; } = new List<CustomerFeedback>();

    [InverseProperty("ServiceRequest")]
    public virtual ICollection<Notification> Notifications { get; set; } = new List<Notification>();

    [InverseProperty("ServiceRequest")]
    public virtual ICollection<ServiceRecord> ServiceRecords { get; set; } = new List<ServiceRecord>();

    [InverseProperty("ServiceRequest")]
    public virtual ICollection<ServiceReminder> ServiceReminders { get; set; } = new List<ServiceReminder>();

    [ForeignKey("TechnicianId")]
    [InverseProperty("ServiceRequests")]
    public virtual Technician? Technician { get; set; }

    [InverseProperty("ServiceRequest")]
    public virtual ICollection<TechnicianSchedulePlan> TechnicianSchedulePlans { get; set; } = new List<TechnicianSchedulePlan>();
}
