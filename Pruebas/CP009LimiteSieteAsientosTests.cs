using Xunit;

public sealed class CP009LimiteSieteAsientosTests : CPTestSupport, IClassFixture<AerolineaWebFactory>
{
    public CP009LimiteSieteAsientosTests(AerolineaWebFactory factory) : base(factory) { }

    [Fact]
    [Trait("Case", "CP-009")]
    [Trait("Priority", "Critical")]
    public void Reserva_NoPermiteOctavaOcupacionEnAeronaveDeSieteAsientos()
    {
        var date = ProximaFecha(2);
        var flight = VueloDePrueba(date, "09:00:00", "10:00:00", 7);
        var error = flight.MotivoNoReservable(8, DateTime.UtcNow);

        Assert.NotNull(error);
        Assert.Contains("7", error);
    }
}
