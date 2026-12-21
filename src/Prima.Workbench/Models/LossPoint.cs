namespace Prima.Workbench.Models
{
    /// <summary>
    /// One point of the loss chart.
    /// </summary>
    /// <param name="Batch">The batch number, counted from the start of the run.</param>
    /// <param name="Loss">The loss of that batch.</param>
    public record LossPoint(double Batch, double Loss);
}
