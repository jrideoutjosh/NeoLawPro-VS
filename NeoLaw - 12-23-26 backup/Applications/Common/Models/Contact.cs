using System;
using System.Collections.Generic;

namespace Common.Models
{
    /// <summary>
    /// Represents a contact in the system
    /// </summary>
    public class Contact
    {
        /// <summary>
        /// Gets or sets the contact ID
        /// </summary>
        public int Id { get; set; }
        
        /// <summary>
        /// Gets or sets the first name
        /// </summary>
        public string FirstName { get; set; }
        
        /// <summary>
        /// Gets or sets the last name
        /// </summary>
        public string LastName { get; set; }
        
        /// <summary>
        /// Gets or sets the email address
        /// </summary>
        public string Email { get; set; }
        
        /// <summary>
        /// Gets or sets the phone number
        /// </summary>
        public string PhoneNumber { get; set; }
        
        /// <summary>
        /// Gets or sets the mobile phone number
        /// </summary>
        public string MobilePhoneNumber { get; set; }
        
        /// <summary>
        /// Gets or sets the fax number
        /// </summary>
        public string FaxNumber { get; set; }
        
        /// <summary>
        /// Gets or sets the title
        /// </summary>
        public string Title { get; set; }
        
        /// <summary>
        /// Gets or sets the company
        /// </summary>
        public string Company { get; set; }
        
        /// <summary>
        /// Gets or sets the address
        /// </summary>
        public string Address { get; set; }
        
        /// <summary>
        /// Gets or sets the city
        /// </summary>
        public string City { get; set; }
        
        /// <summary>
        /// Gets or sets the state
        /// </summary>
        public string State { get; set; }
        
        /// <summary>
        /// Gets or sets the postal code
        /// </summary>
        public string PostalCode { get; set; }
        
        /// <summary>
        /// Gets or sets the country
        /// </summary>
        public string Country { get; set; }
        
        /// <summary>
        /// Gets or sets the client ID
        /// </summary>
        public int? ClientId { get; set; }
        
        /// <summary>
        /// Gets or sets the contact type
        /// </summary>
        public ContactType Type { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the contact is a client
        /// </summary>
        public bool IsClient => ClientId.HasValue;
        
        /// <summary>
        /// Gets or sets a value indicating whether the contact is active
        /// </summary>
        public bool IsActive { get; set; }
        
        /// <summary>
        /// Gets or sets the notes
        /// </summary>
        public string Notes { get; set; }
        
        /// <summary>
        /// Gets or sets the creation date
        /// </summary>
        public DateTime CreationDate { get; set; }
        
        /// <summary>
        /// Gets or sets the last modified date
        /// </summary>
        public DateTime LastModifiedDate { get; set; }
        
        /// <summary>
        /// Gets or sets the last contact date
        /// </summary>
        public DateTime? LastContactDate { get; set; }
        
        /// <summary>
        /// Gets or sets the custom fields
        /// </summary>
        public Dictionary<string, object> CustomFields { get; set; }
        
        /// <summary>
        /// Gets or sets the contact details
        /// </summary>
        public Dictionary<string, string> ContactDetails { get; set; }
        
        /// <summary>
        /// Gets or sets the related contacts
        /// </summary>
        public List<RelatedContact> RelatedContacts { get; set; }
        
        /// <summary>
        /// Gets the full name
        /// </summary>
        public string FullName => $"{FirstName} {LastName}";
        
        /// <summary>
        /// Gets the formatted address
        /// </summary>
        public string FormattedAddress
        {
            get
            {
                var parts = new List<string>();
                
                if (!string.IsNullOrEmpty(Address))
                    parts.Add(Address);
                    
                var cityStateZip = new List<string>();
                
                if (!string.IsNullOrEmpty(City))
                    cityStateZip.Add(City);
                    
                if (!string.IsNullOrEmpty(State))
                    cityStateZip.Add(State);
                    
                if (!string.IsNullOrEmpty(PostalCode))
                    cityStateZip.Add(PostalCode);
                    
                if (cityStateZip.Count > 0)
                    parts.Add(string.Join(", ", cityStateZip));
                    
                if (!string.IsNullOrEmpty(Country))
                    parts.Add(Country);
                    
                return string.Join("\n", parts);
            }
        }
        
        /// <summary>
        /// Initializes a new instance of the Contact class
        /// </summary>
        public Contact()
        {
            CustomFields = new Dictionary<string, object>();
            ContactDetails = new Dictionary<string, string>();
            RelatedContacts = new List<RelatedContact>();
            IsActive = true;
            CreationDate = DateTime.Now;
            LastModifiedDate = DateTime.Now;
        }
    }
    
    /// <summary>
    /// Represents a related contact
    /// </summary>
    public class RelatedContact
    {
        /// <summary>
        /// Gets or sets the related contact ID
        /// </summary>
        public int RelatedContactId { get; set; }
        
        /// <summary>
        /// Gets or sets the relationship type
        /// </summary>
        public string RelationshipType { get; set; }
        
        /// <summary>
        /// Gets or sets a value indicating whether the relationship is bidirectional
        /// </summary>
        public bool IsBidirectional { get; set; }
        
        /// <summary>
        /// Gets or sets the notes
        /// </summary>
        public string Notes { get; set; }
    }
    
    /// <summary>
    /// Represents a contact type
    /// </summary>
    public enum ContactType
    {
        /// <summary>
        /// Client contact
        /// </summary>
        Client,
        
        /// <summary>
        /// Opposing counsel
        /// </summary>
        OpposingCounsel,
        
        /// <summary>
        /// Co-counsel
        /// </summary>
        CoCounsel,
        
        /// <summary>
        /// Witness
        /// </summary>
        Witness,
        
        /// <summary>
        /// Expert
        /// </summary>
        Expert,
        
        /// <summary>
        /// Judge
        /// </summary>
        Judge,
        
        /// <summary>
        /// Court staff
        /// </summary>
        CourtStaff,
        
        /// <summary>
        /// Vendor
        /// </summary>
        Vendor,
        
        /// <summary>
        /// Other
        /// </summary>
        Other
    }
}