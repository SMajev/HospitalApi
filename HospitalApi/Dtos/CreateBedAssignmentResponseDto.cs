namespace HospitalApi.Dtos;

public record CreateBedAssignmentResponseDto(
    int Id,
    string PatientPesel,
    DateTime From,
    DateTime? To,
    BedDto Bed
);