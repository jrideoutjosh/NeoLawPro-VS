using System.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace MatrX.Models
{
    /// <summary>
    /// Represents a contact in the MatrX application
    /// </summary>
    public class Contact : INotifyPropertyChanged
    {
        private string _id;
        private string _prefix;
        private string _firstName;
        private string _middleName;
        private string _lastName;
        private string _suffix;
        private string _nickname;
        private DateTime _birthday;
        private string _company;
        private string _jobTitle;
        private string _department;
        private ContactType _contactType;
        private string _email;
        private string _workEmail;
        private string _personalEmail;
        private string _phone;
        private string _mobilePhone;
        private string _workPhone;
        private string _homePhone;
        private string _fax;
        private string _website;
        private Address _address;
        private Address _workAddress;
        private Address _homeAddress;
        private List<string> _categories;
        private List<string> _tags;
        private string _notes;
        private DateTime _createdDate;
        private DateTime _modifiedDate;
        private List<ContactField> _customFields;
        private bool _isFavorite;
        private string _profilePicture;
        private string _linkedInProfile;
        private string _twitterProfile;
        private string _facebookProfile;
        private string _customSocialMedia;
        private bool _isActive;
        
        /// <summary>
        /// Gets or sets the unique identifier of the contact
        /// </summary>
        public string Id
        {
            get => _id;
            set
            {
                if (_id != value)
                {
                    _id = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the name prefix (Mr., Mrs., Dr., etc.)
        /// </summary>
        public string Prefix
        {
            get => _prefix;
            set
            {
                if (_prefix != value)
                {
                    _prefix = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullName));
                    OnPropertyChanged(nameof(DisplayName));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the first name
        /// </summary>
        public string FirstName
        {
            get => _firstName;
            set
            {
                if (_firstName != value)
                {
                    _firstName = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullName));
                    OnPropertyChanged(nameof(DisplayName));
                    OnPropertyChanged(nameof(Initials));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the middle name
        /// </summary>
        public string MiddleName
        {
            get => _middleName;
            set
            {
                if (_middleName != value)
                {
                    _middleName = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullName));
                    OnPropertyChanged(nameof(DisplayName));
                    OnPropertyChanged(nameof(Initials));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the last name
        /// </summary>
        public string LastName
        {
            get => _lastName;
            set
            {
                if (_lastName != value)
                {
                    _lastName = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullName));
                    OnPropertyChanged(nameof(DisplayName));
                    OnPropertyChanged(nameof(Initials));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the name suffix (Jr., Sr., III, etc.)
        /// </summary>
        public string Suffix
        {
            get => _suffix;
            set
            {
                if (_suffix != value)
                {
                    _suffix = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullName));
                    OnPropertyChanged(nameof(DisplayName));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the nickname
        /// </summary>
        public string Nickname
        {
            get => _nickname;
            set
            {
                if (_nickname != value)
                {
                    _nickname = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DisplayName));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the birthday
        /// </summary>
        public DateTime Birthday
        {
            get => _birthday;
            set
            {
                if (_birthday != value)
                {
                    _birthday = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(Age));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the company
        /// </summary>
        public string Company
        {
            get => _company;
            set
            {
                if (_company != value)
                {
                    _company = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DisplayName));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the job title
        /// </summary>
        public string JobTitle
        {
            get => _jobTitle;
            set
            {
                if (_jobTitle != value)
                {
                    _jobTitle = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the department
        /// </summary>
        public string Department
        {
            get => _department;
            set
            {
                if (_department != value)
                {
                    _department = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the contact type
        /// </summary>
        public ContactType ContactType
        {
            get => _contactType;
            set
            {
                if (_contactType != value)
                {
                    _contactType = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the primary email address
        /// </summary>
        public string Email
        {
            get => _email;
            set
            {
                if (_email != value)
                {
                    _email = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the work email address
        /// </summary>
        public string WorkEmail
        {
            get => _workEmail;
            set
            {
                if (_workEmail != value)
                {
                    _workEmail = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the personal email address
        /// </summary>
        public string PersonalEmail
        {
            get => _personalEmail;
            set
            {
                if (_personalEmail != value)
                {
                    _personalEmail = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the primary phone number
        /// </summary>
        public string Phone
        {
            get => _phone;
            set
            {
                if (_phone != value)
                {
                    _phone = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the mobile phone number
        /// </summary>
        public string MobilePhone
        {
            get => _mobilePhone;
            set
            {
                if (_mobilePhone != value)
                {
                    _mobilePhone = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the work phone number
        /// </summary>
        public string WorkPhone
        {
            get => _workPhone;
            set
            {
                if (_workPhone != value)
                {
                    _workPhone = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the home phone number
        /// </summary>
        public string HomePhone
        {
            get => _homePhone;
            set
            {
                if (_homePhone != value)
                {
                    _homePhone = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the fax number
        /// </summary>
        public string Fax
        {
            get => _fax;
            set
            {
                if (_fax != value)
                {
                    _fax = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the website
        /// </summary>
        public string Website
        {
            get => _website;
            set
            {
                if (_website != value)
                {
                    _website = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the primary address
        /// </summary>
        public Address Address
        {
            get => _address ?? (_address = new Address());
            set
            {
                _address = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the work address
        /// </summary>
        public Address WorkAddress
        {
            get => _workAddress ?? (_workAddress = new Address());
            set
            {
                _workAddress = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the home address
        /// </summary>
        public Address HomeAddress
        {
            get => _homeAddress ?? (_homeAddress = new Address());
            set
            {
                _homeAddress = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the categories this contact belongs to
        /// </summary>
        public List<string> Categories
        {
            get => _categories ?? (_categories = new List<string>());
            set
            {
                _categories = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets the tags for this contact
        /// </summary>
        public List<string> Tags
        {
            get => _tags ?? (_tags = new List<string>());
            set
            {
                _tags = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets additional notes about the contact
        /// </summary>
        public string Notes
        {
            get => _notes;
            set
            {
                if (_notes != value)
                {
                    _notes = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the date when the contact was created
        /// </summary>
        public DateTime CreatedDate
        {
            get => _createdDate;
            set
            {
                if (_createdDate != value)
                {
                    _createdDate = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the date when the contact was last modified
        /// </summary>
        public DateTime ModifiedDate
        {
            get => _modifiedDate;
            set
            {
                if (_modifiedDate != value)
                {
                    _modifiedDate = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the custom fields for this contact
        /// </summary>
        public List<ContactField> CustomFields
        {
            get => _customFields ?? (_customFields = new List<ContactField>());
            set
            {
                _customFields = value;
                OnPropertyChanged();
            }
        }
        
        /// <summary>
        /// Gets or sets whether this contact is marked as a favorite
        /// </summary>
        public bool IsFavorite
        {
            get => _isFavorite;
            set
            {
                if (_isFavorite != value)
                {
                    _isFavorite = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the path to the contact's profile picture
        /// </summary>
        public string ProfilePicture
        {
            get => _profilePicture;
            set
            {
                if (_profilePicture != value)
                {
                    _profilePicture = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the LinkedIn profile URL
        /// </summary>
        public string LinkedInProfile
        {
            get => _linkedInProfile;
            set
            {
                if (_linkedInProfile != value)
                {
                    _linkedInProfile = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the Twitter profile URL
        /// </summary>
        public string TwitterProfile
        {
            get => _twitterProfile;
            set
            {
                if (_twitterProfile != value)
                {
                    _twitterProfile = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the Facebook profile URL
        /// </summary>
        public string FacebookProfile
        {
            get => _facebookProfile;
            set
            {
                if (_facebookProfile != value)
                {
                    _facebookProfile = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets a custom social media profile URL
        /// </summary>
        public string CustomSocialMedia
        {
            get => _customSocialMedia;
            set
            {
                if (_customSocialMedia != value)
                {
                    _customSocialMedia = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets whether this contact is active
        /// </summary>
        public bool IsActive
        {
            get => _isActive;
            set
            {
                if (_isActive != value)
                {
                    _isActive = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets the full name of the contact
        /// </summary>
        public string FullName
        {
            get
            {
                string fullName = "";
                
                if (!string.IsNullOrEmpty(Prefix))
                {
                    fullName += Prefix + " ";
                }
                
                if (!string.IsNullOrEmpty(FirstName))
                {
                    fullName += FirstName + " ";
                }
                
                if (!string.IsNullOrEmpty(MiddleName))
                {
                    fullName += MiddleName + " ";
                }
                
                if (!string.IsNullOrEmpty(LastName))
                {
                    fullName += LastName;
                }
                
                if (!string.IsNullOrEmpty(Suffix))
                {
                    fullName += ", " + Suffix;
                }
                
                return fullName.Trim();
            }
        }
        
        /// <summary>
        /// Gets the display name for the contact
        /// </summary>
        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrEmpty(Nickname))
                {
                    if (!string.IsNullOrEmpty(LastName))
                    {
                        return $"{Nickname} {LastName}";
                    }
                    
                    return Nickname;
                }
                
                if (!string.IsNullOrEmpty(FirstName) || !string.IsNullOrEmpty(LastName))
                {
                    return FullName;
                }
                
                if (!string.IsNullOrEmpty(Company))
                {
                    return Company;
                }
                
                if (!string.IsNullOrEmpty(Email))
                {
                    return Email;
                }
                
                // Fallback to a generic name
                return "Unnamed Contact";
            }
        }
        
        /// <summary>
        /// Gets the age based on the birthday
        /// </summary>
        public int Age
        {
            get
            {
                if (Birthday == DateTime.MinValue)
                {
                    return 0;
                }
                
                int age = DateTime.Now.Year - Birthday.Year;
                
                // Adjust age if birthday hasn't occurred yet this year
                if (DateTime.Now.Month < Birthday.Month || 
                    (DateTime.Now.Month == Birthday.Month && DateTime.Now.Day < Birthday.Day))
                {
                    age--;
                }
                
                return Math.Max(0, age);
            }
        }
        
        /// <summary>
        /// Gets the contact's initials
        /// </summary>
        public string Initials
        {
            get
            {
                string initials = "";
                
                if (!string.IsNullOrEmpty(FirstName) && FirstName.Length > 0)
                {
                    initials += FirstName[0];
                }
                
                if (!string.IsNullOrEmpty(LastName) && LastName.Length > 0)
                {
                    initials += LastName[0];
                }
                
                return initials.ToUpper();
            }
        }
        
        /// <summary>
        /// Creates a new Contact instance
        /// </summary>
        public Contact()
        {
            Id = Guid.NewGuid().ToString();
            CreatedDate = DateTime.Now;
            ModifiedDate = DateTime.Now;
            IsActive = true;
            ContactType = ContactType.Person;
        }
        
        /// <summary>
        /// Validates the email address
        /// </summary>
        /// <param name="email">The email address to validate</param>
        /// <returns>True if the email is valid, false otherwise</returns>
        public static bool IsValidEmail(string email)
        {
            if (string.IsNullOrEmpty(email))
            {
                return false;
            }
            
            // Simple regex for basic email validation
            const string pattern = @"^[^@\s]+@[^@\s]+\.[^@\s]+$";
            return Regex.IsMatch(email, pattern);
        }
        
        /// <summary>
        /// Validates the phone number
        /// </summary>
        /// <param name="phone">The phone number to validate</param>
        /// <returns>True if the phone number is valid, false otherwise</returns>
        public static bool IsValidPhone(string phone)
        {
            if (string.IsNullOrEmpty(phone))
            {
                return false;
            }
            
            // Strip out non-numeric characters
            string numeric = Regex.Replace(phone, @"[^\d]", "");
            
            // Check if we have a reasonable number of digits (at least 7, at most 15)
            return numeric.Length >= 7 && numeric.Length <= 15;
        }
        
        /// <summary>
        /// Formats a phone number for display
        /// </summary>
        /// <param name="phone">The raw phone number</param>
        /// <returns>The formatted phone number</returns>
        public static string FormatPhoneNumber(string phone)
        {
            if (string.IsNullOrEmpty(phone))
            {
                return string.Empty;
            }
            
            // Strip out non-numeric characters
            string numeric = Regex.Replace(phone, @"[^\d]", "");
            
            // Format based on length
            if (numeric.Length == 10) // US format
            {
                return $"({numeric.Substring(0, 3)}) {numeric.Substring(3, 3)}-{numeric.Substring(6)}";
            }
            else if (numeric.Length == 11 && numeric[0] == '1') // US with country code
            {
                return $"+1 ({numeric.Substring(1, 3)}) {numeric.Substring(4, 3)}-{numeric.Substring(7)}";
            }
            
            // For other lengths, just add some basic formatting
            if (numeric.Length > 6)
            {
                return numeric.Insert(numeric.Length - 4, "-");
            }
            
            return phone; // Return as is if we can't format it consistently
        }
        
        /// <summary>
        /// Adds a custom field to the contact
        /// </summary>
        /// <param name="name">The field name</param>
        /// <param name="value">The field value</param>
        public void AddCustomField(string name, string value)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }
            
            // Check if the field already exists
            ContactField existingField = CustomFields.Find(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            
            if (existingField != null)
            {
                // Update existing field
                existingField.Value = value;
            }
            else
            {
                // Add new field
                CustomFields.Add(new ContactField { Name = name, Value = value });
            }
            
            OnPropertyChanged(nameof(CustomFields));
            ModifiedDate = DateTime.Now;
        }
        
        /// <summary>
        /// Removes a custom field from the contact
        /// </summary>
        /// <param name="name">The field name to remove</param>
        public bool RemoveCustomField(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return false;
            }
            
            int count = CustomFields.RemoveAll(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            
            if (count > 0)
            {
                OnPropertyChanged(nameof(CustomFields));
                ModifiedDate = DateTime.Now;
                return true;
            }
            
            return false;
        }
        
        /// <summary>
        /// Adds a tag to the contact
        /// </summary>
        /// <param name="tag">The tag to add</param>
        public void AddTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return;
            }
            
            if (!Tags.Contains(tag))
            {
                Tags.Add(tag);
                OnPropertyChanged(nameof(Tags));
                ModifiedDate = DateTime.Now;
            }
        }
        
        /// <summary>
        /// Removes a tag from the contact
        /// </summary>
        /// <param name="tag">The tag to remove</param>
        public bool RemoveTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return false;
            }
            
            bool removed = Tags.Remove(tag);
            
            if (removed)
            {
                OnPropertyChanged(nameof(Tags));
                ModifiedDate = DateTime.Now;
            }
            
            return removed;
        }
        
        /// <summary>
        /// Adds a category to the contact
        /// </summary>
        /// <param name="category">The category to add</param>
        public void AddCategory(string category)
        {
            if (string.IsNullOrEmpty(category))
            {
                return;
            }
            
            if (!Categories.Contains(category))
            {
                Categories.Add(category);
                OnPropertyChanged(nameof(Categories));
                ModifiedDate = DateTime.Now;
            }
        }
        
        /// <summary>
        /// Removes a category from the contact
        /// </summary>
        /// <param name="category">The category to remove</param>
        public bool RemoveCategory(string category)
        {
            if (string.IsNullOrEmpty(category))
            {
                return false;
            }
            
            bool removed = Categories.Remove(category);
            
            if (removed)
            {
                OnPropertyChanged(nameof(Categories));
                ModifiedDate = DateTime.Now;
            }
            
            return removed;
        }

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            
            // Update modified date whenever a property changes
            if (propertyName != nameof(ModifiedDate))
            {
                ModifiedDate = DateTime.Now;
            }
        }

        #endregion
    }
    
    /// <summary>
    /// Represents the type of contact
    /// </summary>
    public enum ContactType
    {
        Person,
        Company,
        Client,
        Vendor,
        Partner,
        Lead,
        Prospect,
        Other
    }
    
    /// <summary>
    /// Represents an address
    /// </summary>
    public class Address : INotifyPropertyChanged
    {
        private string _street;
        private string _city;
        private string _state;
        private string _zipCode;
        private string _country;
        private string _addressType;
        
        /// <summary>
        /// Gets or sets the street address
        /// </summary>
        public string Street
        {
            get => _street;
            set
            {
                if (_street != value)
                {
                    _street = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullAddress));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the city
        /// </summary>
        public string City
        {
            get => _city;
            set
            {
                if (_city != value)
                {
                    _city = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullAddress));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the state or province
        /// </summary>
        public string State
        {
            get => _state;
            set
            {
                if (_state != value)
                {
                    _state = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullAddress));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the zip or postal code
        /// </summary>
        public string ZipCode
        {
            get => _zipCode;
            set
            {
                if (_zipCode != value)
                {
                    _zipCode = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullAddress));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the country
        /// </summary>
        public string Country
        {
            get => _country;
            set
            {
                if (_country != value)
                {
                    _country = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(FullAddress));
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the address type (Home, Work, etc.)
        /// </summary>
        public string AddressType
        {
            get => _addressType;
            set
            {
                if (_addressType != value)
                {
                    _addressType = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets the full address as a formatted string
        /// </summary>
        public string FullAddress
        {
            get
            {
                List<string> parts = new List<string>();
                
                if (!string.IsNullOrEmpty(Street))
                {
                    parts.Add(Street);
                }
                
                string cityStateZip = "";
                if (!string.IsNullOrEmpty(City))
                {
                    cityStateZip += City;
                }
                
                if (!string.IsNullOrEmpty(State))
                {
                    if (!string.IsNullOrEmpty(cityStateZip))
                    {
                        cityStateZip += ", ";
                    }
                    cityStateZip += State;
                }
                
                if (!string.IsNullOrEmpty(ZipCode))
                {
                    if (!string.IsNullOrEmpty(cityStateZip))
                    {
                        cityStateZip += " ";
                    }
                    cityStateZip += ZipCode;
                }
                
                if (!string.IsNullOrEmpty(cityStateZip))
                {
                    parts.Add(cityStateZip);
                }
                
                if (!string.IsNullOrEmpty(Country))
                {
                    parts.Add(Country);
                }
                
                return string.Join(Environment.NewLine, parts);
            }
        }
        
        /// <summary>
        /// Gets whether the address is empty
        /// </summary>
        public bool IsEmpty
        {
            get
            {
                return string.IsNullOrEmpty(Street) &&
                       string.IsNullOrEmpty(City) &&
                       string.IsNullOrEmpty(State) &&
                       string.IsNullOrEmpty(ZipCode) &&
                       string.IsNullOrEmpty(Country);
            }
        }
        
        /// <summary>
        /// Creates a new Address instance
        /// </summary>
        public Address()
        {
            // Default constructor
        }
        
        /// <summary>
        /// Creates a new Address instance with the specified values
        /// </summary>
        public Address(string street, string city, string state, string zipCode, string country, string addressType = null)
        {
            Street = street;
            City = city;
            State = state;
            ZipCode = zipCode;
            Country = country;
            AddressType = addressType;
        }
        
        /// <summary>
        /// Creates a mailing label string from the address
        /// </summary>
        /// <param name="recipient">The name of the recipient</param>
        /// <returns>A formatted mailing label</returns>
        public string CreateMailingLabel(string recipient = null)
        {
            List<string> parts = new List<string>();
            
            if (!string.IsNullOrEmpty(recipient))
            {
                parts.Add(recipient);
            }
            
            if (!string.IsNullOrEmpty(Street))
            {
                parts.Add(Street);
            }
            
            string cityStateZip = "";
            if (!string.IsNullOrEmpty(City))
            {
                cityStateZip += City;
            }
            
            if (!string.IsNullOrEmpty(State))
            {
                if (!string.IsNullOrEmpty(cityStateZip))
                {
                    cityStateZip += ", ";
                }
                cityStateZip += State;
            }
            
            if (!string.IsNullOrEmpty(ZipCode))
            {
                if (!string.IsNullOrEmpty(cityStateZip))
                {
                    cityStateZip += " ";
                }
                cityStateZip += ZipCode;
            }
            
            if (!string.IsNullOrEmpty(cityStateZip))
            {
                parts.Add(cityStateZip);
            }
            
            if (!string.IsNullOrEmpty(Country))
            {
                parts.Add(Country);
            }
            
            return string.Join(Environment.NewLine, parts);
        }

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion
    }
    
    /// <summary>
    /// Represents a custom field for a contact
    /// </summary>
    public class ContactField : INotifyPropertyChanged
    {
        private string _name;
        private string _value;
        
        /// <summary>
        /// Gets or sets the field name
        /// </summary>
        public string Name
        {
            get => _name;
            set
            {
                if (_name != value)
                {
                    _name = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Gets or sets the field value
        /// </summary>
        public string Value
        {
            get => _value;
            set
            {
                if (_value != value)
                {
                    _value = value;
                    OnPropertyChanged();
                }
            }
        }
        
        /// <summary>
        /// Creates a new ContactField instance
        /// </summary>
        public ContactField()
        {
            // Default constructor
        }
        
        /// <summary>
        /// Creates a new ContactField instance with the specified values
        /// </summary>
        public ContactField(string name, string value)
        {
            Name = name;
            Value = value;
        }

        #region INotifyPropertyChanged

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        #endregion
    }
}