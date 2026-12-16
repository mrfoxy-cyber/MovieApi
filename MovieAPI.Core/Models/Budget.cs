using MovieAPI.Core.Errors;

namespace MovieAPI.Core.Models
{
    public class Budget : TimestampedEntity
    {
        private decimal _amount;
        public int Id { get; set; }
        public int CurrencyId { get; set; }

        public Currencies Currency { get; set; } = null!; //navigation

        /// <summary>Gets or sets the funds allocated to the movie.</summary>
        /// <include file="../Documentation/BusinessRules.xml" path="/businessRules/businessRule[@id='BR-008']" />
        /// <exception cref="ArgumentOutOfRangeException">
        /// The assigned amount is negative.
        /// </exception>
        public decimal Amount
        {
            get => _amount;
            set
            {
                // BR-008 start
                // BR-008 notes: This setter also protects callers that bypass the API.
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(Amount), ErrorMessages.BudgetNegative);
                // BR-008 finish

                _amount = value;
            }
        }
    }
}
