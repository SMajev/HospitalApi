using HospitalApi.Data;
using HospitalApi.Dtos;
using HospitalApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HospitalApi.Controllers;

[ApiController]
[Route("api/patients")]
public class PatientsController : ControllerBase
{
    private readonly HospitalContext _context;

    public PatientsController(HospitalContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<PatientResponseDto>>> GetPatients([FromQuery] string? search)
    {
        var query = _context.Patients
            .Include(p => p.Admissions)
                .ThenInclude(a => a.Ward)
            .Include(p => p.BedAssignments)
                .ThenInclude(ba => ba.Bed)
                    .ThenInclude(b => b.BedType)
            .Include(p => p.BedAssignments)
                .ThenInclude(ba => ba.Bed)
                    .ThenInclude(b => b.Room)
                        .ThenInclude(r => r.Ward)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";

            query = query.Where(p =>
                EF.Functions.Like(p.FirstName, pattern) ||
                EF.Functions.Like(p.LastName, pattern));
        }

        var patients = await query
            .OrderBy(p => p.LastName)
            .ThenBy(p => p.FirstName)
            .Select(p => MapPatient(p))
            .ToListAsync();

        return Ok(patients);
    }

    [HttpPost("{pesel}/bedassignments")]
    public async Task<ActionResult<CreateBedAssignmentResponseDto>> CreateBedAssignment(
        [FromRoute] string pesel,
        [FromBody] CreateBedAssignmentRequestDto request)
    {
        if (request.To.HasValue && request.To.Value <= request.From)
        {
            return BadRequest("Data 'to' musi być późniejsza niż data 'from'.");
        }

        var patientExists = await _context.Patients
            .AnyAsync(p => p.Pesel == pesel);

        if (!patientExists)
        {
            return NotFound($"Nie znaleziono pacjenta o numerze PESEL {pesel}.");
        }

        var wardExists = await _context.Wards
            .AnyAsync(w => w.Name == request.Ward);

        if (!wardExists)
        {
            return NotFound($"Nie znaleziono oddziału o nazwie '{request.Ward}'.");
        }

        var bedTypeExists = await _context.BedTypes
            .AnyAsync(bt => bt.Name == request.BedType);

        if (!bedTypeExists)
        {
            return NotFound($"Nie znaleziono typu łóżka o nazwie '{request.BedType}'.");
        }

        var requestedTo = request.To ?? DateTime.MaxValue;

        var bed = await _context.Beds
            .Include(b => b.BedType)
            .Include(b => b.Room)
                .ThenInclude(r => r.Ward)
            .Include(b => b.BedAssignments)
            .Where(b =>
                b.BedType.Name == request.BedType &&
                b.Room.Ward.Name == request.Ward)
            .Where(b => !b.BedAssignments.Any(ba =>
                ba.From < requestedTo &&
                (ba.To ?? DateTime.MaxValue) > request.From))
            .OrderBy(b => b.Id)
            .FirstOrDefaultAsync();

        if (bed is null)
        {
            return NotFound($"Brak wolnego łóżka typu '{request.BedType}' na oddziale '{request.Ward}' w podanym okresie.");
        }

        var assignment = new BedAssignment
        {
            PatientPesel = pesel,
            BedId = bed.Id,
            From = request.From,
            To = request.To
        };

        _context.BedAssignments.Add(assignment);
        await _context.SaveChangesAsync();

        var response = new CreateBedAssignmentResponseDto(
            assignment.Id,
            assignment.PatientPesel,
            assignment.From,
            assignment.To,
            MapBed(bed)
        );

        return CreatedAtAction(nameof(GetPatients), new { search = pesel }, response);
    }

    private static PatientResponseDto MapPatient(Patient p)
    {
        return new PatientResponseDto(
            p.Pesel,
            p.FirstName,
            p.LastName,
            p.Age,
            p.Sex ? "Male" : "Female",
            p.Admissions.Select(a => new AdmissionDto(
                a.Id,
                a.AdmissionDate,
                a.DischargeDate,
                new WardDto(
                    a.Ward.Id,
                    a.Ward.Name,
                    a.Ward.Description
                )
            )),
            p.BedAssignments.Select(ba => new BedAssignmentDto(
                ba.Id,
                ba.From,
                ba.To,
                MapBed(ba.Bed)
            ))
        );
    }

    private static BedDto MapBed(Bed b)
    {
        return new BedDto(
            b.Id,
            new BedTypeDto(
                b.BedType.Id,
                b.BedType.Name,
                b.BedType.Description
            ),
            new RoomDto(
                b.Room.Id,
                b.Room.HasTv,
                new WardDto(
                    b.Room.Ward.Id,
                    b.Room.Ward.Name,
                    b.Room.Ward.Description
                )
            )
        );
    }
}