namespace TecNM.Api.Core.Security;

public static class AppRoles
{
    public const string Default = "default";
    public const string Student = "student";
    public const string SocialServiceOfficer = "social_service_officer";
    public const string InternshipCoordinator = "internship_coordinator";
    public const string DepartmentHead = "department_head";
    public const string Admin = "admin";

    public const string AdminOrDepartmentHead = "admin,department_head";
    public const string Staff = "admin,department_head,social_service_officer,internship_coordinator";
    public const string SocialServiceStaff = "admin,department_head,social_service_officer";
    public const string InternshipStaff = "admin,department_head,internship_coordinator";
    public const string StaffOrStudent = "admin,department_head,social_service_officer,internship_coordinator,student";
}
