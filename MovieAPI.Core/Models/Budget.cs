using MovieAPI.Core.Errors;

namespace MovieAPI.Core.Models
{
    public class Budget
    {
        private decimal _amount;
        public int Id { get; set; }
        public int CurrencyId { get; set; }

        public Currencies Currency { get; set; } = null!; //navigation

        /// <summary>Gets or sets the funds allocated to the movie.</summary>
        /// <remarks>
        /// Business rule: The budget can be zero or positive.
        /// A cut that would make the budget negative is rejected.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">
        /// The assigned amount is negative.
        /// </exception>
        public decimal Amount
        {
            get => _amount;
            set
            {
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(Amount), ErrorMessages.BudgetNegative);

                _amount = value;
            }
        }
    }
}
