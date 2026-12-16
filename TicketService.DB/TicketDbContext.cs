using Microsoft.EntityFrameworkCore;
using TicketService.Models.Entities;
using TicketService.Models.Enums;

namespace TicketService.DB;

public class TicketDbContext(DbContextOptions<TicketDbContext> options) : DbContext(options)
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketEnrichment> TicketEnrichments => Set<TicketEnrichment>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        configuration.Properties<EnrichmentStatus>().HaveConversion<SnakeCaseEnumConverter<EnrichmentStatus>>();
        configuration.Properties<TicketCategory>().HaveConversion<SnakeCaseEnumConverter<TicketCategory>>();
        configuration.Properties<TicketPriority>().HaveConversion<SnakeCaseEnumConverter<TicketPriority>>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Ticket>(ticket =>
        {
            ticket.ToTable("tickets");
            ticket.HasKey(t => t.Id);
            ticket.Property(t => t.Id).HasColumnName("id");
            ticket.Property(t => t.Subject).HasColumnName("subject");
            ticket.Property(t => t.Message).HasColumnName("message");
            ticket.Property(t => t.CreatedAt).HasColumnName("created_at").HasDefaultValueSql("now()");
            ticket.HasOne(t => t.Enrichment).WithOne().HasForeignKey<TicketEnrichment>(e => e.TicketId);
            ticket.Navigation(t => t.Enrichment).IsRequired();
        });

        model.Entity<TicketEnrichment>(enrichment =>
        {
            enrichment.ToTable("ticket_enrichments");
            enrichment.HasKey(e => e.TicketId);
            enrichment.Property(e => e.TicketId).HasColumnName("ticket_id");
            enrichment.Property(e => e.Status).HasColumnName("status");
            enrichment.Property(e => e.Category).HasColumnName("category");
            enrichment.Property(e => e.Priority).HasColumnName("priority");
            enrichment.Property(e => e.Summary).HasColumnName("summary");
            enrichment.Property(e => e.Attempts).HasColumnName("attempts");
            enrichment.Property(e => e.LastError).HasColumnName("last_error");
            enrichment.Property(e => e.CompletedAt).HasColumnName("completed_at");
        });
    }
}
