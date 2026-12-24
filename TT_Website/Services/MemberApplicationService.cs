using Microsoft.EntityFrameworkCore;
using TT_Website.Data;
using TT_Website.Models;

namespace TT_Website.Services;

public class MemberApplicationService
{
    private readonly AppDbContext _context;

    private readonly NoticeEvents? events;
    public MemberApplicationService(AppDbContext context, NoticeEvents? events = null)
    {
        _context = context;
        this.events = events;
    }

    public async Task<List<MembershipApplication>> GetAllAsync()
    {
        return await _context.MemberApplications
            .AsNoTracking()
            .OrderByDescending(x => x.SubmittedAt)
            .ToListAsync();
    }

    public async Task AddAsync(MembershipApplication application)
    {
        _context.MemberApplications.Add(application);
        await _context.SaveChangesAsync();
        events?.Notify();
    }

    public async Task DeleteAsync(int id)
    {
        var application = await _context.MemberApplications.FindAsync(id);

        if (application == null)
            return;

        _context.MemberApplications.Remove(application);
        await _context.SaveChangesAsync();
        events?.Notify();
    }
}
