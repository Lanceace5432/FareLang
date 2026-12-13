using System.ComponentModel.DataAnnotations;

namespace FareLang.Services
{
    public enum PassengerType
    {
        Regular,
        Student,
        [Display(Name = "Senior Citizen")]
        SeniorCitizen,
        [Display(Name = "PWD")]
        Pwd
    }
}
